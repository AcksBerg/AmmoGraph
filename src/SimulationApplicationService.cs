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
        IBallisticsAdapter adapter;
        ISimulationExecution execution;
        CancellationTokenSource cancellation;
        bool disposed;
        public SimulationRequest Draft { get; private set; }
        public SimulationResult MostRecentResult { get; private set; }
        internal void RestoreResult(SimulationResult result) => MostRecentResult = result;
        public SimulationResult LastAttempt { get; private set; }
        public bool ResultOutdated => MostRecentResult != null && !ReferenceEquals(Draft, MostRecentResult.Request);
        public bool Running => execution != null;
        public int FinishedRuns { get; private set; }
        public string Issue { get; private set; }
        public event Action Changed;

        public SimulationApplicationService(Func<IBallisticsAdapter> adapterFactory, Func<bool> canStart,
            Func<string,bool> templateExists)
        {
            this.adapterFactory = adapterFactory;
            this.canStart = canStart;
            this.templateExists = templateExists;
        }

        public void SetDraft(SimulationRequest request)
        {
            Draft = request;
            Changed?.Invoke();
        }

        public string ValidateDraft()
        {
            var request = Draft;
            if (request == null || request.FiringOrder.Count == 0 || request.FiringOrder.Any(string.IsNullOrWhiteSpace) ||
                string.IsNullOrWhiteSpace(request.HitZone) || !Enum.IsDefined(typeof(ImpactApproach), request.Approach) ||
                double.IsNaN(request.PelletHitPercent) || request.PelletHitPercent < 0 || request.PelletHitPercent > 100)
                return "Native.InvalidDraft";
            if (!request.TargetWellFormed || !request.TargetMatchesEquipment)
                return "Native.InvalidDraft";
            return TemplateReferences.Missing(request, templateExists).Count == 0 ? null : "Native.MissingTemplate";
        }

        public bool Start()
        {
            if (disposed || Running)
                return false;
            Issue = canStart() ? ValidateDraft() : "Native.Unavailable";
            if (Issue == null)
            {
                try
                {
                    if (adapter == null) adapter = adapterFactory();
                    cancellation = new CancellationTokenSource();
                    execution = adapter.Start(Draft, cancellation.Token);
                    FinishedRuns = 0;
                    LastAttempt = null;
                }
                catch (NotSupportedException)
                {
                    Issue = "Native.Unsupported";
                    ResetCancellation();
                }
                catch (InvalidOperationException)
                {
                    Issue = "Native.Unavailable";
                    ResetCancellation();
                }
            }
            Changed?.Invoke();
            return Running;
        }

        public void Cancel() => cancellation?.Cancel();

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
                if (LastAttempt?.Status == SimulationStatus.Completed)
                    MostRecentResult = LastAttempt;
                Issue = "Native." + (LastAttempt?.Status ?? SimulationStatus.Failed);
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
                ResetCancellation();
            }
        }
    }
}
