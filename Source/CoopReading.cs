using System;
using System.Reflection;
using MelonLoader;
using HarmonyLib;
using Il2Cpp;
using SkyCoop;
using SkyCoopClient;
using SkyCoopServer;
[assembly: MelonInfo(typeof(CoopReading), "Coop Reading", "1.4.1", "Codex")]
[assembly: MelonPriority(500)]
[assembly: MelonOptionalDependencies("SkyCoopClient")]
[assembly: HarmonyDontPatchAll]
public sealed class CoopReading : MelonMod
{
    const string Required = "1.0.0";
    const string Download = "https://github.com/Filigrani/SkyCoop/releases/tag/RebornV1";
    static bool enabled;
    static FieldInfo client;

    public override void OnInitializeMelon()
    {
        foreach (var mod in MelonBase.RegisteredMelons)
        {
            if (!string.Equals(mod.GetType().Assembly.GetName().Name, "SkyCoopClient", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(mod.Info.Name, "Sky Co-op Reborn", StringComparison.OrdinalIgnoreCase)) continue;
            string version = mod.Info.Version?.Trim().TrimStart('v', 'V');
            if (string.IsNullOrEmpty(version)) version = "unknown";
            if (version != Required)
                LoggerInstance.Warning($"Sky Co-op Reborn version mismatch. Required: v{Required} (Reborn Public Beta 1). Detected: {version}. Continuing with Coop Reading. Incompatible versions may cause unexpected behavior.");
            else
                LoggerInstance.Msg($"Sky Co-op Reborn v{Required} (Reborn Public Beta 1) detected.");
            try
            {
                InstallHooks();
                enabled = true;
                LoggerInstance.Msg("Coop Reading hooks installed.");
            }
            catch (Exception e)
            {
                enabled = false;
                LoggerInstance.Error($"Coop Reading could not initialize: {e.GetBaseException().Message}. Check your Sky Co-op Reborn installation: {Download}");
            }
            return;
        }
        LoggerInstance.Error($"Sky Co-op Reborn is missing or failed to load. Coop Reading is disabled. Install Sky Co-op Reborn v{Required} (Reborn Public Beta 1) and restart the game. Download: {Download}");
    }

    // Keep all SkyCoop type resolution behind the registration check.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    void InstallHooks()
    {
        client = AccessTools.Field(typeof(PlayersManager).Assembly.GetType("SkyCoop.ModMain"), "Client")
            ?? throw new MissingFieldException("SkyCoop.ModMain.Client");
        HarmonyInstance.PatchAll(typeof(CoopReading).Assembly);
    }

    static bool Synced() => enabled && client.GetValue(null) is Client c && c.m_IsReady;
    static Panel_Inventory_Examine active;
    static TimeOfDay clock;
    static float saved, applied, total, elapsed;
    static long last;
    static bool fast;
    static bool Reading(Panel_Inventory_Examine p) => p && p.isActiveAndEnabled &&
        p.m_ActionInProgressWindow && p.m_ActionInProgressWindow.activeInHierarchy &&
        p.m_ReadInProgress && p.IsReading() && p.m_HoursToRead > 0;

    static float before, readAlpha;
    static bool captured;

    static void Capture()
    {
        if (active || !Synced()) return;
        before = CameraFade.CurrentAlpha;
        captured = !CameraFade.IsFading && before < 1f;
    }

    static void RestoreScreen()
    {
        if (!captured || !Synced()) return;
        captured = false;
        var hud = InterfaceManager.GetPanel<Panel_HUD>();
        if (!hud || !hud.m_AccelTimePopup) return;
        var popup = hud.m_AccelTimePopup;
        float dim = popup.m_NonFullFadeValue;
        float current = CameraFade.CurrentAlpha;
        float target = CameraFade.m_TargetAlpha;
        MelonLogger.Msg($"Reading fade: before={readAlpha:F3} current={current:F3} target={target:F3} popup={dim:F3}");
        // Only undo the partial, callback-free fade used for time acceleration.
        if (dim <= readAlpha || dim >= 1f || CameraFade.m_OnFadeFinished != null ||
            current > dim + .005f || (GameManager.m_Rest && GameManager.m_Rest.IsSleeping())) return;
        if (CameraFade.IsFading ? Math.Abs(target-dim) > .005f :
            (current <= readAlpha || (Math.Abs(current-dim) > .005f && Math.Abs(target-dim) > .005f && Math.Abs(target-readAlpha) > .005f))) return;
        CameraFade.FadeTo(readAlpha, .15f, 0f, null);
        MelonLogger.Msg($"Reading fade restored to {readAlpha:F3}");
    }
    static ResearchItem sessionBook;
    static ResearchItem Book(Panel_Inventory_Examine p) =>
        p && p.m_GearItem ? p.m_GearItem.m_ResearchItem : null;

    static int Remaining(ResearchItem b)
    {
        // Match SkyCoop's whole-minute display, allowing for float drift.
        double minutes = (b.m_TimeRequirementHours - (double)b.m_ElapsedHours) * 60;
        return minutes <= 0 ? 0 : Math.Max(1, (int)Math.Round(minutes, MidpointRounding.AwayFromZero));
    }

    static void Limit(Panel_Inventory_Examine p)
    {
        if (!Synced() || p.m_ReadInProgress) return;
        var b = Book(p);
        if (!b) return;
        int left = Remaining(b);
        if (left > 0) p.m_HoursToRead = Math.Clamp(p.m_HoursToRead, 1, left);
    }

    [HarmonyPatch(typeof(Panel_Inventory_Examine), "RefreshHoursToRead")]
    static class Selection
    {
        [HarmonyPriority(HarmonyLib.Priority.First)]
        static void Prefix(Panel_Inventory_Examine __instance) => Limit(__instance);
        static void Postfix(Panel_Inventory_Examine __instance)
        {
            var p = __instance;
            if (!Synced() || p.m_ReadInProgress || !p.m_ReadHoursIncrease) return;
            var b = Book(p);
            if (b) p.m_ReadHoursIncrease.gameObject.SetActive(p.m_HoursToRead < Remaining(b));
        }
    }

    static void ResetSelection(Panel_Inventory_Examine p)
    {
        var b = Book(p);
        if (!b || b != sessionBook || p.m_ReadInProgress || b.IsResearchComplete()) return;
        int left = Remaining(b);
        if (left <= 0) return;
        p.m_HoursToRead = left;
        p.RefreshHoursToRead();
        MelonLogger.Msg($"Reading selection reset: {left} min remaining");
    }
    static void Begin(Panel_Inventory_Examine p)
    {
        if (!Synced() || !Reading(p) || active == p) return;
        End("replaced"); pending = null;
        // SkyCoop stores selected minutes in the vanilla hours field.
        sessionBook = Book(p);
        total = p.m_HoursToRead * 5f;
        elapsed = 0;
        last = Environment.TickCount64;
        p.m_ProgressBarTimeSeconds = total;
        readAlpha = before;
        active = p;
        MelonLogger.Msg($"Reading started: {p.m_HoursToRead} min");
    }

    [HarmonyPatch(typeof(Panel_Inventory_Examine), "OnRead")]
    static class ReadButton
    {
        [HarmonyPriority(HarmonyLib.Priority.First)]
        static void Prefix(Panel_Inventory_Examine __instance) { Limit(__instance); Capture(); }
        static void Postfix(Panel_Inventory_Examine __instance) => Begin(__instance);
    }
    [HarmonyPatch(typeof(Panel_Inventory_Examine), "StartRead")]
    static class Start
    {
        [HarmonyPriority(HarmonyLib.Priority.First)]
        static void Prefix(Panel_Inventory_Examine __instance) { Limit(__instance); Capture(); }
        static void Postfix(Panel_Inventory_Examine __instance) => Begin(__instance);
    }

    [HarmonyPatch]
    static class Working
    {
        static MethodBase TargetMethod() => AccessTools.Method(typeof(PlayersManager), nameof(PlayersManager.IsCurrentWorking));
        static void Postfix(ref bool __result)
        {
            if (!Synced()) return;
            var p = InterfaceManager.GetPanel<Panel_Inventory_Examine>();
            if (p && pending == p && !Other(p)) __result = false;
            else if (p && p.m_ReadInProgress)
                __result = active == p && elapsed < total && Reading(p);
        }
    }

    static Panel_Inventory_Examine pending;
    static int frames;
    static bool Other(Panel_Inventory_Examine p) => p.m_RepairInProgress || p.m_HarvestInProgress ||
        p.m_CleanInProgress || p.m_SharpenInProgress;

    // SkyCoop checks activeSelf even after the parent inventory has closed.
    static void Cleanup()
    {
        var p = pending;
        if (!p || !Synced() || Other(p)) { captured = false; pending = null; return; }
        var w = p.m_ActionInProgressWindow;
        if (p.m_ReadInProgress && Reading(p))
        {
            // Let the native progress loop settle the book. Never grant XP twice.
            if (++frames < 3) return;
            if (elapsed >= total && p.m_ElapsedProgressBarSeconds >= total)
            {
                MelonLogger.Msg("Reading: retry native progress completion");
                p.UpdateActionProgressBar();
            }
            if (p.m_ReadInProgress && Reading(p))
            {
                MelonLogger.Msg("Reading: closing stalled progress via native cancel");
                p.OnProgressBarCancel();
            }
        }
        pending = null;
        if (!p || Other(p)) return;
        if (p.m_ReadInProgress) p.SetReadInProgress(false);
        if (p.m_TimeAccelerated) p.RestoreTimeOfDay();
        if (w && w.activeSelf)
        {
            p.StopProgressBarAudio();
            if (p.isActiveAndEnabled && w.activeInHierarchy && p.m_MainWindow)
                p.SelectWindow(p.m_MainWindow);
            if (w.activeSelf) w.SetActive(false);
        }
        ResetSelection(p);
        sessionBook = null;
        MelonLogger.Msg($"Reading UI closed: reading={p.m_ReadInProgress}, window={w && w.activeSelf}");
    }
    static void Restore()
    {
        if (!fast) return;
        fast = false;
        if (clock && Math.Abs(clock.GetDayLengthScale()-applied)<0.00001f)
            clock.SetDayLengthScale(saved);
        clock = null;
    }

    static void End(string reason)
    {
        if (ReferenceEquals(active,null)) return;
        pending = active;
        frames = 0;
        active = null;
        try
        {
            if (Synced())
            {
                PlayersManager.m_LocalPlayerData.m_LastSentWorking = false;
                ClientSend.SendIsWorking(false);
                SleepHook.SetEveryoneIsSleeping(false);
            }
        }
        finally
        {
            Restore();
            MelonLogger.Msg($"Reading released: {reason}, {elapsed:F2}/{total:F2}");
        }
    }

    [HarmonyPatch(typeof(Panel_Inventory_Examine), "ReadComplete")]
    static class Finish
    {
        static void Prefix() => End("complete");
    }
    [HarmonyPatch(typeof(Panel_Inventory_Examine), "OnProgressBarCancel")]
    static class Cancel
    {
        static void Prefix() => End("cancel");
    }

    // Keep SkyCoop's normal duration throughout. Advance elapsed seconds instead.
    // The budget runs independently of the native progress bar and its callbacks.
    public override void OnLateUpdate()
    {
        if (!ReferenceEquals(pending,null))
        {
            try { Cleanup(); }
            catch (Exception ex) { pending = null; MelonLogger.Error(ex.ToString()); }
            finally { if (ReferenceEquals(pending,null)) RestoreScreen(); }
        }
        if (ReferenceEquals(active,null)) return;
        try
        {
            var p = active;
            if (!Synced() || !Reading(p)) { End("inactive"); return; }
            long now = Environment.TickCount64;
            float dt = (now-last)/1000f;
            last = now;
            if (dt > 2f) { End("frame timeout"); return; }
            elapsed += dt * (fast ? DataStr.c_SpeedUpTimeScale : 1);
            p.m_ProgressBarTimeSeconds = total;
            elapsed = Math.Max(elapsed, p.m_ElapsedProgressBarSeconds);
            if (!float.IsFinite(elapsed)) { End("invalid progress"); return; }
            p.m_ElapsedProgressBarSeconds = Math.Min(total,elapsed);
            if (elapsed >= total) { End("time limit"); return; }
            if (!SleepHook.s_LastEveryoneIsSleeping) Restore();
            else if (!fast)
            {
                clock = GameManager.GetTimeOfDayComponent();
                if (!clock) { End("missing clock"); return; }
                saved = clock.GetDayLengthScale();
                applied = saved / DataStr.c_SpeedUpTimeScale;
                fast = true;
                clock.SetDayLengthScale(applied);
                applied = clock.GetDayLengthScale();
                MelonLogger.Msg($"Reading accelerated, remaining budget {(total-elapsed)/DataStr.c_SpeedUpTimeScale:F2}s");
            }
        }
        catch (Exception ex) { End("exception"); MelonLogger.Error(ex.ToString()); }
    }
    public override void OnDeinitializeMelon() { if (enabled) End("unload"); enabled = false; }
}





