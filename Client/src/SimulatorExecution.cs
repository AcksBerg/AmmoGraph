using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed partial class SimulatorEditorView
    {
        SimulationResultView resultView;
        SimulationResult presentedResult;
        Button runButton, resultsButton;
        TextMeshProUGUI runCaption, resultCaption, runStatus;
        bool showingResults, awaitingRun;
        SimulationRequest validatedDraft;
        NativeEditorData validatedNative;
        string draftRunIssue;

        void BuildExecutionControls()
        {
            runButton = ui.Button(root, "Run simulation", ToggleExecution, 16);
            resultsButton = ui.Button(root, "Results", () => ShowResults(!showingResults), 16);
            runCaption = runButton.GetComponentInChildren<TextMeshProUGUI>();
            resultCaption = resultsButton.GetComponentInChildren<TextMeshProUGUI>();
            runStatus = ui.Label(root, size: 14);
            runStatus.enableWordWrapping = true;
            GraphUi.Anchor(runStatus.rectTransform, 0, 1, 1, 1, 13, -72, -12, -43);
            GraphUi.Anchor((RectTransform)runButton.transform, 1, 1, 1, 1, -190, -43, -12, -10);
            GraphUi.Anchor((RectTransform)resultsButton.transform, 1, 1, 1, 1, -335, -43, -197, -10);
            GraphUi.Anchor(title.rectTransform, 0, 1, 1, 1, 13, -43, -343, -9);
        }

        string ExecutionIssue()
        {
            if (!application.CanSimulate()) return T(application.NativeAvailabilityIssue ?? "Native.Unavailable");
            if (native == null) return serviceIssue?.Text(text) ?? T("Editor.CatalogLoading");
            if (Draft.TargetKind != TargetSelectionKind.Precise || !Draft.TargetMatchesEquipment)
                return T("Results.SelectTarget");
            if (Draft.FiringOrder.Count == 0) return T("Results.LoadRounds");
            if (EquipmentIssue != null) return EquipmentIssue.Text(text);
            if (MagazineIssue != null && Draft.MagazineTemplate != null) return MagazineIssue.Text(text);
            if (validatedDraft != Draft || validatedNative != native)
            {
                validatedDraft = Draft;
                validatedNative = native;
                draftRunIssue = application.State.Simulation.ValidateDraft();
            }
            return draftRunIssue == null ? null : T(draftRunIssue);
        }

        void ToggleExecution()
        {
            var service = application.State.Simulation;
            if (service.Running)
            {
                service.Cancel();
                TickExecutionControls();
                return;
            }
            if (ExecutionIssue() != null) return;
            CloseAllModals();
            awaitingRun = service.Start();
            TickExecutionControls();
        }

        void TickExecutionControls()
        {
            var service = application.State.Simulation;
            if (awaitingRun && !service.Running)
            {
                awaitingRun = false;
                if (ReferenceEquals(service.LastAttempt, service.MostRecentResult) && service.CanShowResults)
                    ShowResults(true);
            }
            if (showingResults && !service.CanShowResults) ShowResults(false);
            if (showingResults && presentedResult != service.MostRecentResult)
                RefreshResultView();
            title.text = T(showingResults ? "Results.Title" : "Editor.Title");
            runCaption.text = service.Running ? T("Results.Cancel") : T("Results.Run");
            resultCaption.text = T(showingResults ? "Results.Configuration" : "Results.Title");
            resultsButton.interactable = showingResults || service.CanShowResults;
            var issue = service.Running ? null : ExecutionIssue();
            runButton.interactable = service.Running ? !service.Cancelling : issue == null;
            runStatus.color = issue == null ? GraphUi.Muted : GraphUi.Negative;
            string status;
            if (service.Running)
                status = string.Format(T(service.Cancelling ? "Results.Cancelling" : "Results.Progress"), service.FinishedRuns, SimulationRequest.MagazineRuns);
            else if (service.Issue == "Native.Unsupported" && service.IssueDetail == ClientText.PlatesOverhaulDiagnosticsMessage)
                status = T(ClientText.PlatesOverhaulDiagnosticsKey);
            else if (service.Issue != null && service.Issue != "Native.Completed")
                status = T(service.Issue) + (string.IsNullOrEmpty(service.IssueDetail) ? "" : "  ·  " + service.IssueDetail);
            else
                status = issue ?? (service.ResultOutdated ? "" : service.Issue == "Native.Completed" ? T(service.Issue) : T("Results.Ready"));
            if (!service.Running && service.ResultOutdated)
                status = (status.Length == 0 ? "" : status + "  ·  ") + T("Results.RunRequired");
            if (runStatus.text != status) runStatus.text = status;
        }

        internal void ShowResults(bool show)
        {
            if (show && !application.State.Simulation.CanShowResults) return;
            if (show == showingResults) return;
            showingResults = show;
            if (show)
            {
                CloseAllModals();
                ClearTip();
                CloseReferenceCharacter();
                RefreshResultView();
            }
            else
            {
                resultView?.SetVisible(false);
                targetDirty = true;
            }
            content.gameObject.SetActive(!show);
            targetScroll.gameObject.SetActive(!show);
        }

        void RefreshResultView()
        {
            resultView?.Dispose();
            resultView = null;
            presentedResult = application.State.Simulation.MostRecentResult;
            if (presentedResult == null) return;
            resultView = new SimulationResultView(root, ui, application, presentedResult, id => native?.Describe(id),
                path => ResultSlotPath(presentedResult.Request, path), () => reference);
            resultView.SetVisible(showingResults);
        }

        string ResultSlotPath(SimulationRequest request, string path)
        {
            var slots = path.Split('/');
            var captions = new string[slots.Length];
            for (int i = 0; i < slots.Length; i++)
                captions[i] = CoverageSlot(request.Equipment, slots, i)?.Name ?? slots[i];
            return string.Join(" / ", captions);
        }
    }
}
