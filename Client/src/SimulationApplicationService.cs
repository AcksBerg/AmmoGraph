using System;
using System.Linq;
using System.Threading;

namespace AmmoGraph.Client
{
    public sealed class SimulationApplicationService : IDisposable
    {
        readonly Func<IBallisticsAdapter> adapterFactory;
        readonly Func<bool> canStart;
        readonly Func<string,bool> templateExists;
        readonly Func<int> configuredRuns;
        IBallisticsAdapter adapter;
        ISimulationExecution execution;
        CancellationTokenSource cancellation;
        bool disposed;
        bool resultOutdated;
        string targetGeometry;
        public SimulationRequest Draft { get; private set; }
        public SimulationResult MostRecentResult { get; private set; }
        internal void RestoreResult(SimulationResult result, bool invalidated = false)
        {
            MostRecentResult = WorkspaceStore.IsCompleted(result) ? result : null;
            resultOutdated = MostRecentResult != null && (invalidated || !SameInput(Draft, MostRecentResult.Request));
        }
        public SimulationResult LastAttempt { get; private set; }
        public bool ResultOutdated => resultOutdated;
        public bool CanShowResults => MostRecentResult != null && !resultOutdated;
        public bool Running => execution != null;
        public bool Cancelling => Running && cancellation?.IsCancellationRequested == true;
        public SimulationRequest ActiveRequest { get; private set; }
        public int FinishedRuns { get; private set; }
        public string Issue { get; private set; }
        public string IssueDetail { get; private set; }
        public event Action Changed;

        public SimulationApplicationService(Func<IBallisticsAdapter> adapterFactory, Func<bool> canStart,
            Func<string,bool> templateExists) : this(adapterFactory, canStart, templateExists, null) { }

        internal SimulationApplicationService(Func<IBallisticsAdapter> adapterFactory, Func<bool> canStart,
            Func<string,bool> templateExists, Func<int> configuredRuns)
        {
            this.adapterFactory = adapterFactory;
            this.canStart = canStart;
            this.templateExists = templateExists;
            this.configuredRuns = configuredRuns;
        }

        public void SetDraft(SimulationRequest request)
        {
            if (request != null && configuredRuns != null) request = request.WithRunCount(configuredRuns());
            if (CanShowResults && !SameInput(Draft, request))
                resultOutdated = true;
            Draft = request;
            Changed?.Invoke();
        }

        internal bool SynchronizeRunCount()
        {
            if (Draft == null || configuredRuns == null || Draft.RunCount == configuredRuns()) return false;
            SetDraft(Draft);
            return true;
        }

        internal bool ObserveTargetGeometry(string digest)
        {
            if (targetGeometry == digest) return false;
            targetGeometry = digest;
            if (MostRecentResult?.Request?.PreciseTarget is PreciseTargetSelection target && target.GeometryDigest != digest)
                resultOutdated = true;
            Changed?.Invoke();
            return true;
        }

        static bool SameInput(SimulationRequest a, SimulationRequest b) =>
            ReferenceEquals(a, b) || a != null && b != null &&
            a.HitZone == b.HitZone && a.Approach == b.Approach && a.TargetKind == b.TargetKind &&
            a.RunCount == b.RunCount && a.PelletHitPercent == b.PelletHitPercent && a.Seed == b.Seed && a.MagazineTemplate == b.MagazineTemplate &&
            a.ImportedMagazineCapacity == b.ImportedMagazineCapacity && a.FiringOrder.SequenceEqual(b.FiringOrder) &&
            ClientJson.Write(a.PreciseTarget) == ClientJson.Write(b.PreciseTarget) &&
            ClientJson.Write(a.Equipment) == ClientJson.Write(b.Equipment);

        public string ValidateDraft()
        {
            var request = Draft;
            if (request == null || request.FiringOrder.Count == 0 || request.FiringOrder.Any(string.IsNullOrWhiteSpace) ||
                string.IsNullOrWhiteSpace(request.HitZone) || !Enum.IsDefined(typeof(ImpactApproach), request.Approach) ||
                double.IsNaN(request.PelletHitPercent) || request.PelletHitPercent < 0 || request.PelletHitPercent > 100)
                return "Native.InvalidDraft";
            if (!request.TargetWellFormed || !request.TargetMatchesEquipment ||
                targetGeometry != null && request.PreciseTarget != null && request.PreciseTarget.GeometryDigest != targetGeometry)
                return "Native.InvalidDraft";
            return TemplateReferences.Missing(request, templateExists).Count == 0 ? null : "Native.MissingTemplate";
        }

        public bool Start()
        {
            if (disposed || Running)
                return false;
            SynchronizeRunCount();
            Issue = canStart() ? ValidateDraft() : "Native.Unavailable";
            IssueDetail = null;
            if (Issue == null)
            {
                try
                {
                    if (adapter == null) adapter = adapterFactory();
                    cancellation = new CancellationTokenSource();
                    execution = adapter.Start(Draft, cancellation.Token);
                    ActiveRequest = Draft;
                    FinishedRuns = 0;
                    LastAttempt = null;
                }
                catch (NotSupportedException error)
                {
                    Issue = "Native.Unsupported";
                    IssueDetail = error.Message;
                    ResetCancellation();
                }
                catch (InvalidOperationException error)
                {
                    Issue = "Native.Unavailable";
                    IssueDetail = error.Message;
                    ResetCancellation();
                }
                catch (Exception error)
                {
                    Issue = "Native.Failed";
                    IssueDetail = error.GetBaseException().Message;
                    ResetCancellation();
                }
            }
            Changed?.Invoke();
            return Running;
        }

        public void Cancel()
        {
            if (!Running || Cancelling) return;
            cancellation.Cancel();
            Changed?.Invoke();
        }

        public void Advance(double budgetMilliseconds = 2)
        {
            if (execution == null)
                return;
            bool done = execution.Advance(budgetMilliseconds);
            int progress = execution.FinishedRuns;
            bool changed = progress != FinishedRuns;
            FinishedRuns = progress;
            if (done)
            {
                LastAttempt = execution.Result;
                execution.Dispose();
                execution = null;
                ResetCancellation();
                ActiveRequest = null;
                bool complete = WorkspaceStore.IsCompleted(LastAttempt);
                if (complete) RestoreResult(LastAttempt);
                Issue = "Native." + (complete ? SimulationStatus.Completed :
                    LastAttempt?.Status == SimulationStatus.Completed ? SimulationStatus.Failed :
                    LastAttempt?.Status ?? SimulationStatus.Failed);
                IssueDetail = LastAttempt?.Detail;
                changed = true;
            }
            if (changed)
                Changed?.Invoke();
        }

        void ResetCancellation()
        {
            cancellation?.Dispose();
            cancellation = null;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            try
            {
                execution?.Dispose();
                adapter?.Dispose();
            }
            finally
            {
                execution = null;
                ActiveRequest = null;
                ResetCancellation();
            }
        }
    }
}
