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
        ScrollRect runStatusScroll;
        Vector2 statusLayoutSize;
        float statusHeight = 29;
        float ExecutionHeaderHeight => 45 + statusHeight;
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
            runStatusScroll = GraphUi.Scroll(root, "Simulation status", false, true);
            GraphUi.Anchor(EditorFlow.Rect(runStatusScroll), 0, 1, 1, 1, 13, -72, -12, -43);
            GraphUi.AddVerticalScrollbar(runStatusScroll);
            runStatus = ui.Label(runStatusScroll.content, size: 14, alignment: TextAlignmentOptions.TopLeft);
            runStatus.enableWordWrapping = true;
            runStatus.overflowMode = TextOverflowModes.Overflow;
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
            bool failed = !service.Running && service.Issue != null &&
                service.Issue != "Native.Completed" && service.Issue != "Native.Cancelled";
            runStatus.color = issue == null && !failed ? GraphUi.Muted : GraphUi.Negative;
            string status;
            if (service.Running)
                status = string.Format(T(service.Cancelling ? "Results.Cancelling" : "Results.Progress"), service.FinishedRuns, service.ActiveRequest.RunCount);
            else if (service.Issue == "Native.Unsupported" && service.IssueDetail == ClientText.PlatesOverhaulDiagnosticsMessage)
                status = T(ClientText.PlatesOverhaulDiagnosticsKey);
            else if (service.Issue != null && service.Issue != "Native.Completed")
                status = T(service.Issue) + (string.IsNullOrEmpty(service.IssueDetail) ? "" : "\n" + service.IssueDetail);
            else
                status = issue ?? (service.ResultOutdated ? "" : service.Issue == "Native.Completed" ? T(service.Issue) : string.Format(T("Results.Ready"), service.Draft?.RunCount ?? SimulationRequest.MagazineRuns));
            if (!service.Running && service.ResultOutdated)
                status = (status.Length == 0 ? "" : status + (failed ? "\n" : "  ·  ")) + T("Results.RunRequired");
            if (failed && !string.IsNullOrEmpty(service.IssueDetail) && runStatus.text != status) log?.Invoke(status);
            LayoutExecutionStatus(status);
        }

        void LayoutExecutionStatus(string status)
        {
            var size = root.rect.size;
            if (runStatus.text == status && statusLayoutSize == size) return;
            runStatus.text = status;
            statusLayoutSize = size;
            float width = Mathf.Max(30, size.x - 25);
            float maximum = Mathf.Max(29, size.y * .35f);
            float height = Mathf.Ceil(runStatus.GetPreferredValues(status, width, float.PositiveInfinity).y) + 4;
            if (height > maximum)
                height = Mathf.Ceil(runStatus.GetPreferredValues(status, Mathf.Max(30, width - 15), float.PositiveInfinity).y) + 4;
            statusHeight = Mathf.Clamp(height, 29, maximum);
            GraphUi.Anchor(EditorFlow.Rect(runStatusScroll), 0, 1, 1, 1, 13, -43 - statusHeight, -12, -43);
            runStatusScroll.content.sizeDelta = new Vector2(0, Mathf.Max(statusHeight, height));
            GraphUi.FitVerticalScrollbar(runStatusScroll);
            runStatusScroll.verticalNormalizedPosition = 1;
            LayoutPanels();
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
            resultView.SetHeaderHeight(ExecutionHeaderHeight);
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
