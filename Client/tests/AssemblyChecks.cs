using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

internal static class AssemblyChecks
{
    static int checks;

    static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Expected EFT Assembly-CSharp.dll and AmmoGraph.Client.dll");
            return 2;
        }
        try
        {
            using (var game = ModuleDefinition.ReadModule(args[0]))
            using (var addon = ModuleDefinition.ReadModule(args[1]))
                Inspect(game, addon);
            Console.WriteLine(checks + " assembly checks passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    static void Inspect(ModuleDefinition game, ModuleDefinition addon)
    {
        Require(game.Mvid == new Guid("cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7"), "Verified SPT module identity");
        Require(game.GetType("EFT.IEftSession") != null, "Named SPT session type");
        Require(addon.Resources.Any(resource => resource is EmbeddedResource && resource.Name == "AmmoGraph.Client.CameraResetIcon.png"),
            "The reference camera reset icon is embedded in the client");
        MenuIsolation(game, addon);
        var shot = game.GetType("EFT.Ballistics.Shot");
        var damage = game.GetType("EFT.Ballistics.DamageInfo");
        var player = game.GetType("EFT.Player");
        var armor = game.GetType("EFT.InventoryLogic.ArmorComponent");
        var health = game.GetType("EFT.HealthSystem.ActiveHealthController");
        var inventory = game.GetType("EFT.InventoryLogic.Inventory");

        var status = One(player, "SetShotStatus", "BodyPartCollider", shot.FullName, "UnityEngine.Vector3", "UnityEngine.Vector3", "UnityEngine.Vector3");
        var throughput = One(player, "ProceedDamageThroughArmor", damage.FullName + "&", "EBodyPartColliderType", "EArmorPlateCollider", "System.Boolean");
        var applyDamage = One(health, "ApplyDamage", "EBodyPart", "System.Single", damage.FullName);
        var armorDamage = armor.Methods.Single(method => method.Name == "ApplyDamage");
        var durability = armor.Methods.Single(method => method.Name == "ApplyDurabilityDamage");
        var nativeOrdering = inventory.Methods.Single(method => method.Name == "GetPutOnArmorsNonAlloc");
        var templateFactory = One(game.GetType("EFT.ItemFactory"), "CreateItem", "System.String", "System.String", "UnparsedData");
        var calculator = game.GetType("EFT.Ballistics.BallisticsCalculator");
        var calculation = One(calculator, "GetAmmoPenetrationPower", "EFT.InventoryLogic.Ammo", "System.Int32", "EFT.GameRandoms.IRandom");

        Calls(status, "GetPutOnArmorsNonAlloc", "ShotMatches", "Deflects", "SetPenetrationStatus");
        Calls(throughput, "GetPutOnArmorsNonAlloc", "ShotMatches", "ApplyDamage", "get_BluntThroughput");
        Calls(One(armor, "ShotMatches", "EBodyPartColliderType", "EArmorPlateCollider"),
            "get_ArmorColliders", "get_ArmorPlateCollidersMask", "HasFlag");
        Calls(nativeOrdering, "Sort");
        Calls(armorDamage, "ApplyDurabilityDamage", "RealResistance");
        Calls(durability, "RaiseRefreshEvent");
        Calls(applyDamage, "ChangeHealth", "DestroyBodyPart", "Kill", "GetOverDamage");
        Calls(One(health, "DestroyBodyPart", "EBodyPart", "EFT.EDamageType"), "Invoke");
        Calls(templateFactory, "TryGetValue");
        Calls(calculation, "GetNormalDistributedRandomFloat");
        Calls(One(shot, "FormTrajectory", "UnityEngine.Vector3", "UnityEngine.Vector3", "System.Single", "System.Single",
            "System.Single", "EFT.Ballistics.TrajectoryCalculator&"), "get_Instance", "Withdraw", "Initialize");
        Calls(One(calculator, "Create", "UnityEngine.GameObject", "System.Int32", "EFT.ShotDelegate", "System.Boolean"),
            "get_DefaultHitBody", "AddComponent");
        Calls(One(calculator, "CreateShot", "EFT.InventoryLogic.Ammo", "UnityEngine.Vector3", "UnityEngine.Vector3",
            "System.Int32", "System.String", "EFT.InventoryLogic.Item", "System.Single", "System.Int32"), "get_DefaultHitBody", "Create");
        Calls(One(calculator, "CreateMultiProjectileShot", "EFT.InventoryLogic.Ammo", "UnityEngine.Vector3", "UnityEngine.Vector3",
            "System.Single", "System.Collections.Generic.List`1<EFT.Ballistics.Shot>", "System.String", "EFT.InventoryLogic.Item"),
            "get_ProjectileCount", "GetRandomDirection", "CreateShot");
        Calls(One(calculator, "ManualUpdate", "System.Single"), "UpdateShots");
        Calls(One(calculator, "UpdateShots", "System.Single"), "Tick", "get_AreAllFragmentsFinished", "Release");
        Calls(One(shot, "Release", shot.FullName), "ReturnShotToPool");
        Calls(One(shot, "CreateFragments"), "IsTargetPenetrated", "IsBulletFragmented", "CreateBulletFragments", "CreateDeviatedFragment");
        Calls(One(player, "SetupBodyPartCollider", "BodyPartCollider", "System.Boolean"), "SetUpPlayer", "set_layer");
        Calls(One(game.GetType("PlayerBones"), "SetArmorPlateCollidersState", "EArmorPlateCollider"), "HasFlag", "SetActive");

        var stack = game.GetType("EFT.InventoryLogic.StackSlot");
        Calls(stack.Methods.Single(method => method.Name == "PopToNowhere"), "Last", "Remove", "SplitToNowhere");
        var fire = addon.GetType("AmmoGraph.Client.NativeRun").Methods.Single(method => method.Name == "Fire");
        Calls(fire, "GetAmmoPenetrationPower", "SetShotStatus", "ProcessArmor", "RequireHealth", "ApplyContact");
        Calls(addon.GetType("AmmoGraph.Client.DiagnosticTarget").Methods.Single(method => method.Name == "ProcessArmor"),
            "ProceedDamageThroughArmor");
        var calls = addon.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody)
            .SelectMany(References).ToArray();
        Require(!calls.Any(call => call.Name == "RunNetworkTransaction" || call.Name == "TryRunNetworkTransaction"
            || call.Name == "PopToNowhere"), "Addon IL contains no calls to the inventory transaction or magazine consumption entry points");
        Require(!References(fire).Any(call => call.DeclaringType.FullName == shot.FullName &&
            (call.Name == "Create" || call.Name == "Release" || call.Name == "Tick")), "Direct contact avoids trajectory and pool dependencies");
        var magazine = addon.GetType("AmmoGraph.Client.FlightMagazine");
        Calls(One(magazine, "BeginCartridge", "System.String"), "Create");
        Calls(magazine.NestedTypes.SelectMany(type => type.Methods).Concat(magazine.Methods)
            .Single(method => method.HasBody && References(method).Any(call => call.Name == "CreateMultiProjectileShot")),
            "CreateShot", "CreateMultiProjectileShot");
        Calls(One(magazine, "OnNativeImpact", shot.FullName), "ApplyHit");
        var hooks = addon.GetType("AmmoGraph.Client.FlightHooks");
        Calls(hooks.Methods.Single(method => method.Name == "Raycast"), "Raycast", "RaycastNonAlloc");
        Calls(hooks.Methods.Single(method => method.Name == "Dispose"), "UnpatchSelf");
        var hookInstall = hooks.Methods.Single(method => method.IsConstructor && !method.IsStatic);
        var compatiblePostfixSites = hookInstall.Body.Instructions.Where(instruction =>
            instruction.Operand is MethodReference method && method.DeclaringType.FullName == hooks.FullName &&
            method.Name == "Setup" && instruction.Previous.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_1).ToArray();
        Require(compatiblePostfixSites.Length == 1 &&
            Equals(compatiblePostfixSites[0].Previous.Previous.Previous.Operand, "UseScopedDurabilityEvent"),
            "Foreign postfix composition is confined to the durability-event redirect");
        var hookGuard = hooks.Methods.Single(method => method.Name == "RequireCompatiblePatches");
        Calls(hookGuard, "GetPatchInfo", "AllowsObservers", "Unsupported");
        var nativeBoundary = addon.GetType("AmmoGraph.Client.NativePatchBoundary");
        var observerGuard = nativeBoundary.Methods.Single(method => method.Name == "AllowsObservers");
        Calls(observerGuard, "GetPatchInfo");
        var patchKinds = observerGuard.Body.Instructions.Select(instruction => instruction.Operand as FieldReference)
            .Where(field => field?.DeclaringType.FullName == "HarmonyLib.Patches").Select(field => field.Name).ToArray();
        Require(new[] { "Prefixes", "Postfixes", "Transpilers", "Finalizers", "ILManipulators" }.All(patchKinds.Contains),
            "Private native redirects distinguish observer patches from replacement-capable patches");
        Calls(nativeBoundary.Methods.Single(method => method.Name == "Observer"), "get_ReturnType", "GetParameters");
        Require(!calls.Any(call => call.Name == "CreateGameWorld" || call.Name == "StartRaid" ||
            (call.DeclaringType.FullName.Contains("Singleton`1<EFT.GameWorld>") && call.Name != "get_Instance" &&
                call.Name != "get_Instantiated")), "Addon does not create, register or start a raid world");

        var validation = addon.GetType("AmmoGraph.Client.SimulationValidation");
        Calls(validation.Methods.Single(method => method.Name == "Validate"), "get_MaxCount", "CheckCompatibility");
        var equipment = addon.GetType("AmmoGraph.Client.VirtualEquipmentBuilder");
        Calls(equipment.Methods.Single(method => method.Name == "Install"), "CheckCompatibility", "Add", "AddWithoutRestrictions");
        var catalog = addon.GetType("AmmoGraph.Client.NativeHitZoneCatalog");
        Calls(catalog.Methods.Single(method => method.Name == "Resolve"), "Raycast");
        var scheduler = addon.GetType("AmmoGraph.Client.NativeSimulation");
        Calls(scheduler.Methods.Single(method => method.Name == "Step"), "Validate", "BeginCartridge", "Advance", "Snapshot");
        var editor = addon.GetType("AmmoGraph.Client.SimulatorEditorView");
        var editorData = addon.GetType("AmmoGraph.Client.NativeEditorData");
        var preview = addon.GetType("AmmoGraph.Client.NativeProtectionPreview");
        var art = addon.GetType("AmmoGraph.Client.GraphItemArt");
        var passive = addon.GetType("AmmoGraph.Client.PassiveEftVisuals");
        var preset = addon.GetType("AmmoGraph.Client.NativeMagazinePresetImport");
        var protection = addon.GetType("AmmoGraph.Client.ProtectionCharacteristics");
        var protectionInput = addon.GetType("AmmoGraph.Client.ProtectionCardInput");
        Calls(art.Methods.Single(method => method.Name == "Attach"), "TryGetCachedIcon", "TryGetIconPath");
        Calls(art.Methods.Single(method => method.Name == "ReadHash"), "GetItemHash");
        Calls(art.Methods.Single(method => method.Name == "ReadPng"), "Read", "get_Length", "Dispose");
        Calls(art.Methods.Single(method => method.Name == "Tick"), "OrderByDescending", "LoadDiskIcon", "AcquireNative");
        Calls(art.Methods.Single(method => method.Name == "LoadDiskIcon"), "ReadPng", "Publish");
        Require(!Methods(art).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.Name == "Run" && call.DeclaringType.FullName == "System.Threading.Tasks.Task"),
            "Artwork disk reads finish in their admitted menu slice");
        Calls(art.Methods.Single(method => method.Name == "Publish"), "LoadImage", "CreateSprite", "Show");
        Calls(art.Methods.Single(method => method.Name == "Clear"), "Release");
        var nativeArt = addon.GetType("AmmoGraph.Client.NativeItemArt");
        var iconCapture = addon.GetType("AmmoGraph.Client.NativeIconCapture");
        var acquisition = nativeArt.NestedTypes.Single(type => type.Name.Contains("<AcquireCore>")).Methods.Single(method => method.Name == "MoveNext");
        Calls(acquisition, "CloneVisibleItem", "Retain", "LoadBundles", "CreateItemAsync", "ReturnToPool");
        var nativeBundleLease = addon.GetType("AmmoGraph.Client.NativeBundleLease");
        Require(Methods(nativeArt).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.DeclaringType.FullName == nativeBundleLease.FullName && call.Name == "ReleaseIfRetained"),
            "Native item artwork routes cleanup through verified release state");
        Calls(One(nativeBundleLease, "ReleaseIfRetained", "Diz.DependencyManager.DependencyGraph`1/Token<Diz.Resources.IEasyBundle>"), "Release");
        var slotOwnership = addon.GetType("AmmoGraph.Client.ReferenceSlotOwnership");
        var verifySlot = One(slotOwnership, "Verified", "System.Reflection.MethodInfo");
        Calls(verifySlot, "get_ModuleVersionId", "get_ReturnType");
        Require(!References(verifySlot).Any(call => call.Name == "GetPatchInfo"),
            "Reference slot signature admission is independent of installed mod identities");
        Calls(slotOwnership.Methods.Single(method => method.Name == "BeginHandoff"), "FindOwner", "Returned", "Add");
        Calls(slotOwnership.Methods.Single(method => method.Name == "EndHandoff"), "Returned", "IsChildOf", "ReturnUnpublished");
        Calls(slotOwnership.Methods.Single(method => method.Name == "EndReturn"), "Returned", "RecoverNativeReturn", "RecordReturn");
        Calls(slotOwnership.Methods.Single(method => method.Name == "RequireEquipment"), "TryGetValue", "get_Model", "IsChildOf");
        Calls(slotOwnership.Methods.Single(method => method.Name == "RequireRetired"), "get_Count", "RequireHealthy");
        Require(addon.AssemblyReferences.All(reference => reference.Name != "ODT-EngineFixes"),
            "Reference slot lifecycle adds no EngineFixes assembly dependency");
        var platesLayout = addon.GetType("AmmoGraph.Client.PlateOverhaulLayout");
        Calls(platesLayout.Methods.Single(method => method.Name == "Read"), "GetPatchInfo");
        Require(!Methods(platesLayout).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.Name == "VerifiedAssembly" || call.Name == "ComputeHash"), "Effective geometry uses the live schema independently of DLL fingerprints");
        Calls(platesLayout.Methods.Single(method => method.Name == "ValidateAnchors"), "Any");
        Require(!Methods(art).Concat(Methods(nativeArt)).Concat(Methods(iconCapture)).SelectMany(References).Any(call => call.Name == "LoadItemIcon" ||
            call.Name == "GetItemIcon" || call.Name == "GetItemSpriteAsync" || call.Name == "LoadFromUserCacheAsync" ||
            call.Name == "FillIconWithNewSpriteAsync" || call.Name == "SaveIconAsync" || call.Name == "ClearMemoryCache" ||
            call.Name == "RenderModel" || call.Name == "Write" || call.Name == "EncodeToPNG"),
            "Virtual item artwork avoids the unscoped native generator, cache mutation and file writes");
        var capture = iconCapture.Methods.Single(method => method.Name == "Capture");
        Calls(capture, "PoseModelByPivot", "Replace", "Render", "Restore", "ReleaseTemporary", "CreateSprite");
        Require(capture.Body.ExceptionHandlers.Any(handler => handler.HandlerType == Mono.Cecil.Cil.ExceptionHandlerType.Finally),
            "The scoped icon capture unwinds owned targets and render state on failure");
        var detailHover = addon.GetType("AmmoGraph.Client.ProtectionDetailHover");
        Calls(detailHover.Methods.Single(method => method.Name == "OwnsPointer"), "get_pointerCurrentRaycast", "IsChildOf");
        var artAssets = addon.GetType("AmmoGraph.Client.ProtectionSlotArt/Assets");
        Calls(artAssets.Methods.Single(method => method.Name == "Empty"), "Load");
        Calls(artAssets.Methods.Single(method => method.Name == "Badge"), "Load");
        var thumbnail = addon.GetType("AmmoGraph.Client.EditorThumbnail");
        Require(!thumbnail.Methods.Any(method => method.Name == "Update"), "Virtual thumbnails have no frame polling");
        Calls(thumbnail.Methods.Single(method => method.Name == "VisibilityChanged"), "ScheduleVisibility");
        Require(!References(thumbnail.Methods.Single(method => method.Name == "VisibilityChanged")).Any(call =>
            call.Name == "Show" || call.Name == "Disconnect" || call.Name == "Connect" || call.Name == "set_enabled"),
            "Cull callbacks only record visibility while Unity enumerates graphics");
        Calls(art.Methods.Single(method => method.Name == "Tick"), "ApplyVisibility");
        Calls(editor.Methods.Single(method => method.Name == "DrawGearRow"), "RootPresentation", "DrawProtectionCard");
        Calls(editorData.Methods.Single(method => method.Name == "RootPresentation"), "GetSlot");
        Calls(editor.Methods.Single(method => method.Name == "TickVisible"), "TickReferenceCharacter", "TickCoverage", "AdvanceProtectionCatalog");
        Calls(editor.Methods.Single(method => method.Name == "DrawTarget"), "DrawCoverageRows", "DrawPelletOptions", "get_Height", "ResizeLast");
        Calls(One(editor, "DrawCoverageRows"), "CoverageSlot", "At", "Describe", "Add");
        Calls(editor.Methods.Single(method => method.Name == "CoverageSlot"), "RootPresentation", "AttachmentPresentation");
        Calls(editor.Methods.Single(method => method.Name == "TickCoverage"), "get_HasCoverageTarget", "get_Ready", "CheckCoverage");
        Calls(editor.Methods.Single(method => method.Name == "CheckCoverage"), "Inspect", "DrawCoverageRows");
        Require(!References(editor.Methods.Single(method => method.Name == "DrawTarget")).Any(call => call.Name == "CheckCoverage"),
            "Constructing the permanent coverage panel does not execute a native query");
        Require(!Methods(addon.GetType("AmmoGraph.Client.ContinuousRows")).SelectMany(References).Any(call => call.Name == "PerformClipping"),
            "Virtual rows use the normal Unity canvas clipping pass");
        Require(addon.GetType("AmmoGraph.Client.TabOverflow") == null && addon.GetType("AmmoGraph.Client.TabBarWheel") == null,
            "The Character tab uses the native layout without a second overflow manager");
        Require(!Methods(addon.GetType("AmmoGraph.Client.NativeAmmoTable")).SelectMany(References).Any(call => call.Name == "Hover" || call.Name == "set_Changed"),
            "Table rows no longer publish graph hover");
        Calls(editorData.Methods.Single(method => method.Name == "MagazineIssue"), "get_MaxCount", "CheckMagazineCompatibility");
        Calls(editorData.Methods.Single(method => method.Name == "CreateMagazineArtwork"),
            "get_Owner", "get_CurrentAddress", "GetMaxVisibleAmmo", "Reverse", "Add");
        Calls(addon.GetType("AmmoGraph.Client.EquipmentSpec").Methods.Single(method => method.Name == "ForArtwork"), "ForArtwork");
        Calls(editor.Methods.Single(method => method.Name == "RenderInspection"), "KeepProtectionArt");
        Calls(editorData.Methods.Single(method => method.Name == "CheckMagazineCompatibility"), "CheckCompatibility");
        var inspect = preview.Methods.Single(method => method.Name == "Inspect");
        Calls(inspect, "RequireCompatible", "DetachedArmor", "CreateScene", "GetPhysicsScene",
            "SetArmorPlateCollidersState", "Resolve", "ResolvePrecise", "Raycast", "get_normal", "Angle", "Release");
        Calls(editor.Methods.Single(method => method.Name == "DrawReferenceImpactAngle"), "Put", "UpdateReferenceImpactAngle", "Tooltip");
        Calls(preview.Methods.Single(method => method.Name == "DetachedArmor"), "Build", "ReadDetachedArmor");
        Calls(preview.Methods.Single(method => method.Name == "ReadDetachedArmor"), "GetPutOnArmorsNonAlloc", "GetAllItems");
        Require(!Methods(preview).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.DeclaringType.Name == "EffectiveNativeLayout" || call.DeclaringType.Name == "NativeRun" ||
            call.Name == "CreateProfile" || call.Name == "SetUpPlayer" || call.Name == "ApplyDamage"),
            "Coverage neither constructs a combatant nor crosses into the flight compatibility contract");
        Require(!Methods(preview).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.DeclaringType.FullName == "UnityEngine.Physics" && call.Name != "get_defaultPhysicsScene"),
            "Coverage never queries the shared default physics scene");
        var coverageLayout = addon.GetType("AmmoGraph.Client.NativeCoverageLayout");
        Calls(coverageLayout.Methods.Single(method => method.Name == "RequireCompatible"), "Assess");
        Calls(coverageLayout.Methods.Single(method => method.Name == "Assess"), "GetPatchInfo", "Rejected", "EffectiveEquipment");
        var install = equipment.Methods.Single(method => method.Name == "Install");
        Calls(install, "get_CurrentAddress", "get_StringTemplateId");
        Require(install.Body.Instructions.Any(instruction => instruction.Operand is FieldReference field && field.Name == "Container"),
            "The effective native item address is checked against the owned destination slot");
        Calls(addon.GetType("AmmoGraph.Client.EffectiveNativeLayout").Methods.Single(method => method.Name == "Unsupported"), "Rejected");
        var healthLayout = addon.GetType("AmmoGraph.Client.VerifiedDamageLayout");
        Calls(healthLayout.Methods.Single(method => method.Name == "Read"), "GetPatchInfo", "RequireOrbitDiagnosticsIdle");
        var effectiveFlight = addon.GetType("AmmoGraph.Client.EffectiveNativeLayout");
        Calls(effectiveFlight.Methods.Single(method => method.Name == "InitializeArmor"),
            "RequireHealth", "GetArmorCache", "GetPutOnArmorsNonAlloc", "VerifyOwnedArmor");
        Calls(effectiveFlight.Methods.Single(method => method.Name == "VerifyArmor"),
            "RequireHealth", "RequireFlightDiagnosticsIdle", "GetArmorCache", "VerifyOwnedArmor");
        Require(!Methods(healthLayout).Concat(Methods(effectiveFlight))
            .Where(method => method.HasBody).SelectMany(References).Any(call => call.Name == "VerifiedAssembly"),
            "Effective native flight and health admission do not require a foreign DLL fingerprint");
        var healthContact = healthLayout.Methods.Single(method => method.Name == "ApplyContact");
        Calls(healthContact, "RequireOrbitDiagnosticsIdle", "VerifyTarget", "SetHealth", "ApplyDamage");
        Require(healthContact.Body.ExceptionHandlers.Any(handler => handler.HandlerType == Mono.Cecil.Cil.ExceptionHandlerType.Finally &&
            healthContact.Body.Instructions.Where(i => i.Offset >= handler.HandlerStart.Offset &&
                (handler.HandlerEnd == null || i.Offset < handler.HandlerEnd.Offset))
                .Any(i => i.Operand is MethodReference m && m.Name == "SetHealth")),
            "The Rupture isolation path restores the detached health back-reference in finally");
        Require(!Methods(healthLayout).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.DeclaringType.FullName == "HarmonyLib.Harmony" && call.Name != "GetPatchInfo"),
            "Health compatibility inspects registration metadata without manipulating foreign Harmony patches");
        Calls(addon.GetType("AmmoGraph.Client.OwnedPhysicsSceneRelease").Methods.Single(method => method.Name == "Release"),
            "UnloadScene", "UnloadSceneAsync");
        Calls(preset.Methods.Single(method => method.Name == "Import"), "Expand");
        Calls(preset.Methods.Single(method => method.Name == "Expand"), "RequireMainThread", "get_HasRepeatingAmmo", "SetItem", "GetMagTemplate", "ToArray", "Reverse");
        Calls(preset.Methods.Single(method => method.Name == "Move"), "CanMove", "set_TopCount", "set_BottomCount");
        Calls(editor.Methods.Single(method => method.Name == "MovePatternCell"), "Move");
        Require(!preset.Methods.Any(method => method.Name == "DisplayIndex" || method.Name == "MoveDisplayed"),
            "Magazine editing uses native display indices directly");
        var magWindow = game.GetType("EFT.UI.Builds.MagPresetsWindow/CG_LoadMagClickHandler");
        var nativeUi = game.GetType("EFT.UI.ItemUiContext/CG_ApplyMagPreset");
        Calls(magWindow.Methods.Single(method => method.Name == "MoveNext"), "ApplyMagPreset");
        Calls(nativeUi.Methods.Single(method => method.Name == "MoveNext"), "Apply", "FlushOperationQueue");
        Calls(game.GetType("EFT.InventoryLogic.Magazine").Methods.Single(method => method.Name == "FirstRealAmmo"), "get_Last");
        var referenceView = addon.GetType("AmmoGraph.Client.ReferenceTargetPreview");
        Calls(referenceView.Methods.Single(method => method.Name == "Tick"), "HideLostImage", "AssignWork", "Draw");
        Calls(referenceView.Methods.Single(method => method.Name == "AssignWork"), "Invoke");
        Require(Methods(referenceView).Where(method => method.HasBody && method.Name.StartsWith("<Tick>", StringComparison.Ordinal))
            .SelectMany(References).Any(call => call.Name == "ChangeEquipment"), "Reference updates its exact owned equipment work");
        var surfaceSelection = addon.GetType("AmmoGraph.Client.ReferenceSurface");
        Calls(surfaceSelection.Methods.Single(method => method.Name == "VerifiedVertices"),
            "GetBonesPerVertex", "GetAllBoneWeights");
        var gpu = addon.GetType("AmmoGraph.Client.ReferenceGpuMesh");
        Calls(gpu.Methods.Single(method => method.Name == "CopyPositions"),
            "GetVertexBuffer", "GetIndexBuffer", "GetSubMesh", "SetIndices");
        Calls(gpu.Methods.Single(method => method.Name == "Read"), "Request", "WaitForCompletion", "Dispose");
        var referenceRender = addon.GetType("AmmoGraph.Client.ReferenceCameraRender");
        Calls(referenceRender.Methods.Single(method => method.Name == "EnsureTarget"), "get_rect", "set_aspect", "set_targetTexture");
        Calls(referenceRender.Methods.Single(method => method.Name == "RayForTexel"),
            "get_HasImage", "RayForViewport");
        Calls(referenceRender.Methods.Single(method => method.Name == "RayForRenderTexel"), "IsCreated", "RayForViewport");
        Calls(referenceRender.Methods.Single(method => method.Name == "RayForViewport"), "Floor", "ViewportPointToRay");
        Calls(referenceRender.Methods.Single(method => method.Name == "Frame"), "ResetProjectionMatrix", "set_projectionMatrix");
        var target = addon.GetType("AmmoGraph.Client.ReferenceTargetPreview");
        Calls(target.Methods.Single(method => method.Name == "ShowForQuery"), "Show");
        Calls(target.Methods.Single(method => method.Name == "Pick"), "ShowForQuery", "HideIdleModel");
        Calls(target.Methods.Single(method => method.Name == "Tick"), "Draw", "HideIdleModel");
        Calls(target.Methods.Single(method => method.Name == "Tick"), "TakeChange", "VerifyCurrentGeometry");
        Calls(target.Methods.Single(method => method.Name == "VerifyCurrentGeometry"), "ReplaceCatalog", "ClearOutlines");
        var replace = addon.GetType("AmmoGraph.Client.ReferenceTargetGeometry").Methods.Single(method => method.Name == "ReplaceCatalog");
        Calls(replace, "BuildReference", "SetActive", "Destroy");
        Require(References(replace).All(call => call.Name != "RefreshMeshes" && call.Name != "Bind"),
            "live plate edits retire only the owned native collider hierarchy");
        Calls(target.Methods.Single(method => method.Name == "PrepareOverlays"),
            "FrameCharacter", "CanShow", "DrawMarker", "EquippedPlateShapes", "IntegratedOutlines", "GroupBy", "Any", "DrawOutline");
        Calls(target.Methods.Single(method => method.Name == "FrameCharacter"), "TryRotationBounds", "KeepBodyInView", "Frame");
        Calls(target.Methods.Single(method => method.Name == "ApplyTilt"), "RotateAround");
        Calls(target.Methods.Single(method => method.Name == "Rotate" && method.Parameters.Count == 2), "Rotate", "Repeat", "ApplyTilt", "CameraChanged");
        Calls(target.Methods.Single(method => method.Name == "ResetCamera"), "SetRotation", "ApplyTilt");
        var overlayPredicates = Methods(target).Where(method => method.HasBody && method.Name.StartsWith("<PrepareOverlays>", StringComparison.Ordinal))
            .SelectMany(References).Select(call => call.Name).ToArray();
        Require(overlayPredicates.Contains("PlateVisible") && overlayPredicates.Contains("IntegratedVisible"),
            "Protection outline visibility checks the native constituent shapes");
        Calls(target.Methods.Single(method => method.Name == "IntegratedOutlines"), "EquippedIntegratedShapes");
        var protectionPreview = addon.GetType("AmmoGraph.Client.NativeProtectionPreview");
        var covers = protectionPreview.Methods.Single(method => method.Name == "Covers");
        Calls(covers, "ShotMatches");
        Require(covers.Body.Instructions.Any(instruction => instruction.Operand is FieldReference field && field.Name == "Durability"),
            "Integrated coverage checks the native durability before matching the hit zone");
        Calls(referenceRender.Methods.Single(method => method.Name == "Draw" && method.Parameters.Count == 2),
            "Invoke", "AddCommandBuffer", "RemoveCommandBuffer");
        var overlay = addon.GetType("AmmoGraph.Client.ReferenceOverlay");
        Require(References(overlay.Methods.Single(method => method.Name == "DrawOutline")).Any(call =>
            call.Name == "Edges" && call.DeclaringType.Name == "CompoundPlateOutline"),
            "Compound plate meshes draw geometric union edges");
        Require(Methods(overlay).SelectMany(References).All(call =>
            call.DeclaringType.Name != "GameObject" && call.Name != "AddComponent"),
            "reference overlays never allocate objects visible to surface queries or physics");
        var depth = addon.GetType("AmmoGraph.Client.ReferenceDepthProbe");
        Calls(depth.Methods.Single(method => method.Name == "Compare"),
            "GetTemporary", "AddCommandBuffer", "ReadPixels", "RemoveCommandBuffer", "ReleaseTemporary", "Destroy");
        Require(Methods(gpu).SelectMany(References).All(call =>
            call.Name != "UploadMeshData" && call.Name != "set_vertexBufferTarget" && call.Name != "set_indexBufferTarget"),
            "GPU surface acquisition does not modify native shared mesh data or buffer flags");
        Calls(editor.Methods.Single(method => method.Name == "VisorActions"), "CreatePresentation", "FindVisors");
        Calls(editor.Methods.Single(method => method.Name == "ApplyVisorAction"), "VisorActions", "Toggle");
        Require(!editor.Methods.Any(method => method.Name == "DrawLegacyProjection"),
            "normal editor omits the legacy reference projection");
        Calls(editor.Methods.Single(method => method.Name == "PopupBounds"), "GetWorldCorners", "FromRoot");
        var place = passive.Methods.Single(method => method.Name == "Place");
        Calls(place, "Rect", "AddComponent", "set_sprite", "set_material", "set_type", "set_raycastTarget");
        Require(!References(place).Any(call => call.Name == "Instantiate" || call.Name == "Destroy"),
            "Passive artwork does not clone native objects or destroy borrowed resources");
        Calls(protectionInput.Methods.Single(method => method.Name == "IsEditing"), "op_Equality", "GetComponent", "op_Inequality");
        Calls(protection.Methods.Single(method => method.Name == "Read"), "CreatePresentation", "get_TotalWeight", "GetAttributeIcon");
        var editorCalls = new[] { editor, editorData, preview, art, nativeArt, iconCapture }.SelectMany(Methods).Where(method => method.HasBody)
            .SelectMany(References).ToArray();
        Require(!editorCalls.Any(call =>
            call.DeclaringType.Name == "ItemView" || call.DeclaringType.Name == "GridView" || call.DeclaringType.Name == "SlotView" ||
            call.DeclaringType.Name == "ItemUiContext" || call.DeclaringType.Name == "InventoryController" ||
            call.Name == "Fire" || call.Name == "CreateShot" || call.Name == "CreateMultiProjectileShot"),
            "Editor and coverage preview call neither inventory presentation and transaction paths nor native projectile creation");
        var popupCalls = new[] { passive, preset }.SelectMany(Methods).Where(method => method.HasBody)
            .SelectMany(References).ToArray();
        Require(!popupCalls.Any(call =>
            call.DeclaringType.Name == "MagPreset" && call.Name == "Apply" ||
            call.DeclaringType.Name == "ItemUiContext" && call.Name != "get_Instance" ||
            (call.DeclaringType.Name == "InfoWindow" || call.DeclaringType.Name == "MagPresetsWindow" ||
             call.DeclaringType.Name == "MagPresetEditor" || call.DeclaringType.Name == "ModSlotView") && call.Name == "Show" ||
            call.DeclaringType.Name.Contains("MagBuildsStorage") && call.Name != "get_Presets" ||
            call.Name == "ApplyMagPreset"), "Popup presentation and preset import exclude live initialization, context registration and preset writes");
        Require(!new[] { protection, protectionInput }.SelectMany(Methods).Where(method => method.HasBody).SelectMany(References)
            .Any(call => call.Name == "TranslateCommand" || call.Name == "ShowContextMenu" || call.Name == "SetupItemPreview" ||
                 call.Name == "GetWeaponPreview" || call.Name == "ReturnToPool" || call.Name == "RunNetworkTransaction"),
            "Protection input and characteristics avoid live commands, context menus and the shared native preview pool");
        var plugin = addon.GetType("AmmoGraph.Client.ClientPlugin");
        var app = addon.GetType("AmmoGraph.Client.ClientApplication");
        Require(plugin.Fields.Any(field => field.Name == "startupSettings" && field.IsStatic),
            "Plugin keeps its diagnostic settings for the lifetime of the process");
        var startup = plugin.Methods.Single(method => method.Name == "Initialize");
        Calls(startup, "get_Application", "get_Character", "get_ObserveGame", "get_Reference", "CaptureMainThread");
        Calls(app.Methods.Single(method => method.Name == "BeginReference"), "Load");
        Require(References(app.Methods.Single(method => method.Name == "Tick")).All(call =>
            call.DeclaringType.Name != "SptReferenceTransport"), "Application tick reaches transport only through guarded scheduling");
        Require(References(plugin.Methods.Single(method => method.Name == "Update")).All(call =>
            call.Name != "CaptureMainThread" && call.DeclaringType.Name != "SptReferenceTransport"), "Plugin update does not bootstrap disabled native subsystems");
        if (addon.GetType("AmmoGraph.Client.DiagnosticPlugin") == null)
            Require(new[] { "DiagnosticPlugin", "TrajectoryDiagnostic", "DiagnosticFlightGeometry", "ProductionDiagnostic", "InfrastructureDiagnostic", "CharacterUiDiagnostic", "EditorUiDiagnostic", "UsabilityDiagnostic", "ProtectionDiagnostic" }
                .All(name => addon.GetType("AmmoGraph.Client." + name) == null), "Integration build excludes diagnostic fixtures");
    }

    static void MenuIsolation(ModuleDefinition game, ModuleDefinition addon)
    {
        var menu = game.GetType("EFT.UI.MenuScreen");
        Require(menu.Fields.Any(field => field.Name == "_playerButton" && field.FieldType.FullName == "EFT.UI.DefaultUIButton") &&
            menu.Fields.Any(field => field.Name == "_reconnectAvailable" && field.FieldType.FullName == "System.Boolean"),
            "Installed native menu exposes the exact Character button and reconnect state");
        Calls(One(menu, "ChangeToReconnectionAvailable", "System.Boolean"), "SetActive");
        var receiver = addon.GetType("AmmoGraph.Client.CharacterAdmission");
        Calls(One(receiver, "get_IsCurrent"), "get_SessionReady", "CurrentCharacter");
        Calls(One(receiver, "get_SessionReady"), "get_Session", "GetValue");
        var current = receiver.Methods.Single(method => method.Name == "CurrentCharacter");
        Calls(current, "get_CurrentScreenController", "get_InRaid", "WorldFreeOrRetainedHideout", "LocalHideoutPlayer", "get_OriginalInventory");
        Calls(One(receiver, "WorldFreeOrRetainedHideout", "EFT.UI.Screens.EftScreenManager"), "get_WorldFree", "LocalHideoutPlayer", "TryGetScreen");
        Calls(One(receiver, "LocalHideoutPlayer"), "get_Status", "get_PlayerOwner", "get_IsGuest", "get_HideoutPlayer");
        var localView = One(receiver, "IsLocalHideoutView", "System.Object");
        Calls(localView, "LocalHideoutPlayer");
        Require(localView.Body.Instructions.Select(instruction => instruction.Operand).OfType<TypeReference>().Any(type =>
            type.FullName == "EFT.UI.EftBattleUIScreen/HideoutBattleUIScreenController"),
            "First-person Hideout uses its own native HUD signal");
        Require(current.Body.Instructions.Select(instruction => instruction.Operand).OfType<TypeReference>().Any(type =>
            type.FullName == "EFT.UI.InventoryScreen/HideoutInventoryScreenController"),
            "Admission tests the exact native Hideout inventory controller");
        var wake = addon.GetType("AmmoGraph.Client.HideoutCharacterWake");
        Calls(One(wake, "OnEnable"), "WakeFromHideout");
        Require(wake.Methods.All(method => method.Name == ".ctor" || method.Name == "OnEnable"),
            "Hideout re-entry uses only a passive native screen activation signal");
        var plugin = addon.GetType("AmmoGraph.Client.ClientPlugin");
        Calls(One(plugin, "OnEnable"), "get_IsCurrent", "Bootstrap", "set_enabled");
        Calls(One(plugin, "Update"), "get_IsCurrent", "RevokePluginAdmission", "Tick");
        Calls(One(receiver, "RevokePluginAdmission"), "Unlisten", "Close");
        Calls(One(receiver, "Unlisten"), "ReleaseItemMenus", "ClearItemRequest");
        Calls(One(receiver, "OnEnable"), "BindLobbyWake", "WakeFromMenu", "AddListener");
        Calls(One(receiver, "OnDisable"), "RemoveListener");
        Calls(One(receiver, "TryWake"), "get_SessionReady", "CurrentCharacter", "CanReturnThroughTaskbar", "Listen", "ScreenChanged");
        var lobbyWake = addon.GetType("AmmoGraph.Client.LobbyCharacterWake");
        Calls(One(lobbyWake, "OnEnable"), "AddListener", "Retry");
        Calls(One(lobbyWake, "OnDisable"), "RemoveListener", "StopAllCoroutines");
        Calls(One(lobbyWake, "RetryLater"), "VerifyNativeShow", "StartCoroutine");
        Require(Methods(lobbyWake).All(method => method.Name != "Update" && method.Name != "LateUpdate"),
            "Lobby wake uses the visible native taskbar lifecycle and explicit Character selection");
        Calls(One(receiver, "ScreenChanged", "EFT.UI.Screens.EEftScreenType"), "CurrentCharacter", "CanReturnThroughTaskbar", "ReleaseItemMenus", "Unlisten");
        var navigation = receiver.Methods.Single(method => method.Name == "CanReturnThroughTaskbar");
        Calls(navigation, "WorldFreeOrRetainedHideout", "GetType", "ReferenceEquals");
        Require(game.GetType("EFT.UI.Settings.SettingsScreen/RaidSettingsScreenController").BaseType.FullName ==
            "EFT.UI.Settings.SettingsScreen/SettingsScreenController" &&
            game.GetType("EFT.UI.Settings.SettingsScreen/SettingsInMatchingScreenController").BaseType.FullName ==
            "EFT.UI.Settings.SettingsScreen/SettingsScreenController", "The installed raid and matchmaking settings use distinct controller subclasses");
        var sourceMenu = addon.GetType("AmmoGraph.Client.NativeItemMenus");
        var menuContext = game.GetType("EFT.UI.ItemUiContext");
        Calls(One(menuContext, "ShowContextMenu", "EFT.InventoryLogic.ItemContext", "UnityEngine.Vector2"), "GetItemContextInteractions", "Show");
        Calls(One(sourceMenu, "Dispose"), "RetireMenu", "Unpatch");
        var itemImport = addon.GetType("AmmoGraph.Client.NativeItemImport");
        var readMagazine = One(itemImport, "ReadMagazine", "EFT.InventoryLogic.Magazine");
        Calls(readMagazine, "get_Cartridges", "get_Items", "FirstRealAmmo");
        Require(readMagazine.Body.Instructions.Select(instruction => instruction.Operand).OfType<FieldReference>()
            .Any(field => field.Name == "StackObjectsCount"), "Physical magazine snapshots read exact native stack counts");
        Require(Methods(itemImport).Where(method => method.HasBody).SelectMany(References).All(call =>
            call.DeclaringType.Namespace != "EFT.InventoryLogic" ||
            !(call.Name.StartsWith("set_", StringComparison.Ordinal) || call.Name == "PopToNowhere" ||
              call.Name == "Add" || call.Name == "Remove" || call.Name == "Apply")),
            "The live source readers do not invoke native inventory mutation");
        var tabs = addon.GetType("AmmoGraph.Client.CharacterTabs");
        Calls(One(tabs, "Tick"), "CurrentCharacter");
        Calls(One(tabs, "Show"), "CurrentCharacter");
        Require(!Methods(tabs).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.DeclaringType.FullName == "HarmonyLib.Harmony"), "Character tabs have no Harmony detours or wrapped native coroutine");
        var application = addon.GetType("AmmoGraph.Client.ClientApplication");
        Calls(One(application, "CanSimulate"), "get_NativeFlightAvailable");
        var flight = addon.GetType("AmmoGraph.Client.FlightMagazine");
        Calls(One(flight, "BeginCartridge", "System.String"), "VerifyArmor");
        Calls(One(flight, "VerifyPrivateFlight"), "GetComponentsInChildren", "MoveGameObjectToScene", "Simulate", "Enter");
        Require(Methods(flight).Where(method => method.HasBody).SelectMany(References).All(call =>
            call.DeclaringType.FullName != "UnityEngine.Physics" || call.Name == "get_defaultPhysicsScene"),
            "The native flight magazine uses no default-scene physics queries");
        var plot = addon.GetType("AmmoGraph.Client.NativeSimulationPlot");
        Calls(plot.Methods.Single(method => method.Name == "OnPopulateMesh"), "Visible", "Plot", "Stroke");
        var resultView = addon.GetType("AmmoGraph.Client.SimulationResultView");
        var simulatorEditor = addon.GetType("AmmoGraph.Client.SimulatorEditorView");
        Calls(One(simulatorEditor, "LayoutExecutionStatus", "System.String"), "GetPreferredValues", "FitVerticalScrollbar", "LayoutPanels");
        Calls(One(simulatorEditor, "LayoutPanels"), "get_ExecutionHeaderHeight", "SetHeaderHeight");
        Calls(One(resultView, "SetHeaderHeight", "System.Single"), "set_offsetMax");
        Calls(One(resultView, "ChartPresentationChanged"), "ApplyChartPreferences", "QueueGraphSave");
        Calls(One(flight, "OnNativeImpact", "EFT.Ballistics.Shot"), "BeginArmorObservation", "ApplyHit", "IncludeNativeStop");
        var flightHooks = addon.GetType("AmmoGraph.Client.FlightHooks");
        Calls(One(flightHooks, "ObserveArmorDurability", "EFT.InventoryLogic.ArmorComponent"), "RecordArmorContact");
        var scope = addon.GetType("AmmoGraph.Client.FlightScope");
        Calls(One(scope, "RecordArmorContact", "EFT.InventoryLogic.ArmorComponent"), "ReferenceEquals");
        Require(Methods(resultView).Where(method => method.HasBody).SelectMany(References).All(call =>
            call.DeclaringType.Name != "NativeBallisticsAdapter" && call.DeclaringType.Name != "SimulationApplicationService"),
            "Result viewport, toggles and details do not reach simulation execution");
        Calls(One(application, "SaveWorkspace"), "get_IsAdmitted", "Save");
        Calls(One(application, "get_IsAdmitted"), "get_ManagedThreadId", "Invoke");
        Require(!Methods(application).Where(method => method.HasBody).SelectMany(References).Any(call =>
            call.DeclaringType.FullName == "System.Threading.Tasks.Task" && (call.Name == "Run" || call.Name == "Wait")),
            "Application has no asynchronous or waited workspace worker");
        Require(!References(One(application, "Shutdown", "System.Action`1<System.String>")).Any(call =>
            call.Name == "SaveWorkspace" || call.Name == "Save" || call.Name == "SaveLocal"),
            "Character departure performs no workspace commit");
        Require(!addon.AssemblyReferences.Any(reference => reference.Name == "Fika.Core" || reference.Name == "Rupture" ||
            reference.Name == "ORBIT"), "Fika, Rupture and ORBIT remain optional at assembly load");
    }

    static IEnumerable<MethodDefinition> Methods(TypeDefinition type) =>
        type.Methods.Concat(type.NestedTypes.SelectMany(Methods));

    static MethodDefinition One(TypeDefinition type, string name, params string[] parameters)
    {
        var result = type.Methods.SingleOrDefault(method => method.Name == name &&
            method.Parameters.Select(parameter => parameter.ParameterType.FullName).SequenceEqual(parameters));
        Require(result != null, type.FullName + "." + name + " signature");
        return result;
    }

    static IEnumerable<MethodReference> References(MethodDefinition method)
    {
        return method.Body.Instructions.Select(instruction => instruction.Operand).OfType<MethodReference>();
    }

    static void Calls(MethodDefinition method, params string[] names)
    {
        var references = References(method).Select(call => call.Name).ToArray();
        foreach (string name in names)
            Require(references.Contains(name), method.DeclaringType.Name + "." + method.Name + " calls " + name);
    }

    static void Require(bool expected, string message)
    {
        if (!expected)
            throw new InvalidOperationException("FAIL " + message);
        Console.WriteLine("PASS " + message);
        checks++;
    }
}
