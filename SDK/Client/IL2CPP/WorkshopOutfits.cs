using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Customization;
using EFT.UI;
using EFT.UI.Screens;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using SPTushonka.Common.Http;
using UnityEngine;
using Part = EFT.EBodyModelPart;
using Controller = EFT.UI.InventoryScreen.InventoryScreenController;
using Entry = CharacterBridge.StudioPanel.Closet.Entry;
using Suit = CharacterBridge.OutfitCatalog.CompleteSuit;
using NativeTask = Il2CppSystem.Threading.Tasks.Task;
using Position = Il2CppSystem.Nullable<UnityEngine.Vector3>;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    readonly StudioPanel.Closet closet = new();
    readonly Dictionary<PlayerModelView, Preview> views = new();
    InventoryScreen inventory;
    Controller lobby;
    Harmony bindings;
    static WorkshopRuntime observer;
    EFT.Profile listed, voiceProfile;
    long refreshAt;
    string checkedRole, lastReason;
    Dictionary<string, Suit> suits = new(StringComparer.OrdinalIgnoreCase);
    Pending pending;
    string queued, queuedValue;

    sealed record Preview(PlayerVisualRepresentation Visual, InventoryController Inventory,
        Il2CppSystem.Action Created, float Update, Position Position, bool Animate, NativeTask Loading);
    sealed record Pending(string Action, string Value, EFT.Profile Profile, BodyCustomization Live,
        BodyCustomization Before, Suit Suit, Task<string> Request);
    static EFT.Profile Current => Singleton<ClientApplication<IEftSession>>.Instance?.Session?.Profile;
    static bool Same(IIl2CppObjectBase a, IIl2CppObjectBase b) =>
        a != null && b != null && a.Pointer == b.Pointer;

    internal void ObserveMenus()
    {
        if (bindings != null) return;
        Previews.Start();
        bindings = new Harmony("com.volcano.characterbridge.workshop.views");
        try
        {
            bindings.Patch(AccessTools.DeclaredMethod(typeof(InventoryScreen), "Show", new[] { typeof(Controller) }),
                postfix: Hook(nameof(InventoryOpened)));
            bindings.Patch(AccessTools.DeclaredMethod(typeof(InventoryScreen), "Close", Type.EmptyTypes),
                prefix: Hook(nameof(InventoryClosed)));
            bindings.Patch(AccessTools.DeclaredMethod(typeof(PlayerModelView), "Show", new[]
                { typeof(PlayerVisualRepresentation), typeof(InventoryController), typeof(Il2CppSystem.Action),
                  typeof(float), typeof(Position), typeof(bool) }), postfix: Hook(nameof(ViewShown)));
            bindings.Patch(AccessTools.DeclaredMethod(typeof(PlayerModelView), "Close", Type.EmptyTypes),
                prefix: Hook(nameof(ViewClosed)));
            bindings.Patch(AccessTools.DeclaredMethod(typeof(InGameBundles), "TakePhrasePath", new[] { typeof(string) }),
                prefix: Hook(nameof(ResolveVoice)));
            bindings.Patch(AccessTools.DeclaredMethod(typeof(PlayerBody.SlotView), "DestroyCurrentModel", Type.EmptyTypes),
                prefix: Hook(nameof(BeforeUndress)));
            observer = this;
            log("Workshop preview and clothing observers ready");
        }
        catch (Exception e)
        {
            StopMenus();
            observerFailed = true;
            log("Workshop observer unavailable: " + e);
        }
    }

    static bool ResolveVoice(string __0, ref string __result)
    {
        if (observer == null || __0 == null || !__0.StartsWith("cbv_", StringComparison.Ordinal) ||
            !System.Text.RegularExpressions.Regex.IsMatch(__0, @"\Acbv_[a-z][a-z0-9]{1,29}_[a-z][a-z0-9]{0,19}\z")) return true;
        string key = "voices/" + __0 + "_voice.bundle";
        if (!SptContent.Index.TryGet(key, out _)) return true;
        __result = key;
        return false;
    }

    static void InventoryOpened(InventoryScreen __instance, Controller __0)
    {
        var w = observer;
        if (w == null) return;
        w.inventory = __instance;
        w.lobby = __0;
        w.refreshAt = 0;
    }

    static void InventoryClosed(InventoryScreen __instance)
    {
        var w = observer;
        if (w == null || w.inventory != __instance) return;
        w.inventory = null;
        w.lobby = null;
        w.refreshAt = 0;
    }

    static void ViewShown(PlayerModelView __instance, PlayerVisualRepresentation __0, InventoryController __1,
        Il2CppSystem.Action __2, float __3, Position __4, bool __5, NativeTask __result)
    {
        var w = observer;
        if (w == null || !__instance) return;
        w.views.Remove(__instance);
        w.gearAt = 0;
        try
        {
            if (__0 == null || !Same(__0.Customization, Current?.Customization) ||
                __instance.GetComponentInParent<TacticalClothingView>()) return;
            w.views[__instance] = new Preview(__0, __1, __2, __3, __4, __5, __result);
        }
        catch (Exception error) { w.log("Workshop preview observer: " + error.Message); }
    }

    static void ViewClosed(PlayerModelView __instance)
    {
        if (__instance && observer?.views.Remove(__instance) == true) observer.gearAt = 0;
    }

    void StopMenus()
    {
        observerFailed = false;
        if (observer == this) observer = null;
        var hooks = bindings;
        bindings = null;
        try { hooks?.UnpatchSelf(); } catch (Exception e) { log("Workshop menu cleanup: " + e.Message); }
        views.Clear();
        inventory = null;
        lobby = null;
        listed = voiceProfile = null;
        suits.Clear();
        queued = null;
        if (pending != null)
        {
            _ = pending.Request.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            pending = null;
        }
        closet.busy = false;
    }

    string Block(EFT.Profile profile)
    {
        if (observer != this) return "请启用客户端并等待工坊预览接口就绪";
        var screen = EftScreenManager.Instance?.CurrentBaseScreenController;
        var world = Singleton<GameWorld>.Instance;
        if (profile == null || profile.Side == EPlayerSide.Savage || (world && !world.TryCast<HideoutGameWorld>()) ||
            screen == null || screen.Closed || !OutfitCatalog.MenuScreen(screen.ScreenType) ||
            screen.Cast<Il2CppSystem.Object>().TryCast<MenuScreen.RaidMainMenuScreenController>() != null)
            return "请在主菜单、仓库、商人、市场或藏身处切换角色";
        if (!inventory || !inventory.isActiveAndEnabled)
            return screen.ScreenType == EEftScreenType.Inventory ? "正在打开仓库" : null;
        if (lobby?.TryCast<InventoryScreen.LobbyInventoryScreenController>() == null || lobby.InRaid ||
            lobby.IsInventoryBlocked || !Same(profile, lobby.Profile)) return "当前仓库不可更换角色";
        if (inventory._equippedSuites == null || inventory._oldCustomization == null) return "外观尚未就绪";
        if (inventory._equippedSuites.Count != 0) return "请先关闭并重开仓库，保存手动试穿";
        return inventory.CurrentTab is EInventoryTab.Overall or EInventoryTab.Gear or EInventoryTab.Achievements
            or EInventoryTab.Health or EInventoryTab.Skills or EInventoryTab.Map
            ? null : "请先切回角色总览或装备页";
    }

    static IEnumerable<T> ReadNative<T>(Il2CppSystem.Collections.Generic.IEnumerable<T> source)
    {
        var it = source.GetEnumerator();
        try { while (it.MoveNext()) yield return it.Current; }
        finally { it.Dispose(); }
    }

    Dictionary<string, Suit> Resolve(EFT.Profile profile, Dictionary<string, string> issues)
    {
        var solver = Singleton<CustomizationSolver>.Instance;
        if (solver == null) return new(StringComparer.OrdinalIgnoreCase);
        var available = new List<CustomizationSuite>();
        foreach (var suit in ReadNative(solver.GetAvailableSuites(profile.Side, profile.Info.GameVersion)))
        {
            if (suit.TryCast<UpperBodySuit>() is { } upper) available.Add(upper);
            else if (suit.TryCast<LowerBodySuit>() is { } lower) available.Add(lower);
        }
        return OutfitCatalog.Resolve(packs.Keys, solver.ClothingTemplates.ToArray(),
            ReadNative(solver.GetAvailableHeads(profile.Side)), available, issues);
    }

    void RefreshOutfits()
    {
        refreshAt = Environment.TickCount64 + 1000;
        closet.rows.Clear();
        suits.Clear();
        try
        {
            listed = Current;
            lastReason = Block(listed);
            if (lastReason != null || !Same(voiceProfile, listed))
            {
                voiceProfile = null;
                closet.sounds.Clear();
                closet.voiceMessage = lastReason ?? "请刷新语音列表";
            }
            var issues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (lastReason == null) suits = Resolve(listed, issues);
            foreach (var pair in packs.OrderBy(x => x.Value, StringComparer.Ordinal))
            {
                suits.TryGetValue(pair.Key, out var suit);
                closet.rows.Add(new Entry { id = pair.Key, label = pair.Value,
                    current = suit != null && suit.Matches(listed.Customization),
                    reason = lastReason != null ? "暂不可切换" : suit != null ? null :
                        issues.GetValueOrDefault(pair.Key, "等待外观加载") });
            }
            closet.message = lastReason ?? "选择后自动保存并刷新预览";
            log($"Workshop outfits available={suits.Count}/{packs.Count} screen={lastReason ?? "ready"}");
        }
        catch (Exception e) { lastReason = closet.message = "读取外观失败，请刷新"; log("Workshop outfits: " + e); }
    }

    void Queue(string action, string value)
    {
        if (closet.busy) return;
        closet.busy = true;
        queued = action;
        queuedValue = value;
    }

    void TickOutfits()
    {
        try
        {
            if (pending != null)
            {
                if (pending.Request.IsCompleted) Complete(pending);
                return;
            }
            if (queued != null)
            {
                string action = queued;
                queued = null;
                Begin(action, queuedValue);
                return;
            }
            if (!opened) return;
            if (checkedRole != panel.SelectedRole || Environment.TickCount64 >= refreshAt &&
                (closet.rows.Count != packs.Count || NeedsRefresh()))
            {
                checkedRole = panel.SelectedRole;
                RefreshOutfits();
            }
            if (checkedRole == null) return;
            Entry unique = null;
            foreach (var row in closet.rows)
                if (row.label == checkedRole)
                {
                    if (unique != null) { unique = null; break; }
                    unique = row;
                }
            panel.CanSwitch = unique != null && unique.reason == null && !closet.busy;
            panel.SwitchHelp = lastReason ?? unique?.reason ?? "整套切换，保留当前语音";
            panel.SwitchText = !panel.CanSwitch ? unique?.reason ?? "请从列表选择" : unique.current ? "刷新预览" : "切换该角色";
        }
        catch (Exception error)
        {
            closet.message = closet.voiceMessage = "操作未确认，请刷新核对";
            closet.busy = false;
            pending = null;
            refreshAt = Environment.TickCount64 + 1000;
            log("Workshop operation: " + error.GetType().Name);
        }
    }

    bool NeedsRefresh()
    {
        refreshAt = Environment.TickCount64 + 1000;
        var current = Current;
        if (!Same(current, listed) || Block(current) != lastReason) return true;
        foreach (var row in closet.rows)
            if (suits.TryGetValue(row.id, out var suit) && row.current != suit.Matches(current.Customization)) return true;
        return false;
    }

    static readonly Part[] Saved = { Part.Head, Part.Body, Part.Hands, Part.Feet, Part.Voice };
    static bool Unchanged(BodyCustomization before, BodyCustomization current)
    {
        foreach (var part in Saved)
        {
            bool had = before.TryGetValue(part, out var old);
            if (had != current.TryGetValue(part, out var next) || had && !old.Equals(next)) return false;
        }
        return true;
    }

    void Begin(string action, string value)
    {
        var profile = Current;
        string reason = Block(profile);
        if (reason != null || !Same(profile, listed))
        {
            closet.busy = false;
            closet.message = closet.voiceMessage = reason ?? "档案已切换，请刷新";
            return;
        }
        var live = profile.Customization;
        Suit suit = null;
        if (action == "outfit")
        {
            if (!Resolve(profile, null).TryGetValue(value, out suit)) throw new InvalidOperationException();
            if (suit.Matches(live))
            {
                closet.busy = false;
                Reload(profile);
                return;
            }
        }
        else if (action == "voice")
        {
            if (!Same(profile, voiceProfile) || !closet.sounds.Exists(v => v.id == value && !v.current))
                throw new InvalidOperationException();
        }
        else if (action != "list") throw new InvalidOperationException();
        var before = new BodyCustomization(live);
        string payload = JsonSerializer.Serialize(new { Action = action, Value = value ?? "", Profile = profile.Id });
        closet.message = closet.voiceMessage = action == "list" ? "正在读取语音…" : "正在保存…";
        var request = RequestHandler.PostJsonAsync("/characterbridge/v1/workshop", payload);
        pending = new Pending(action, value, profile, live, before, suit, request);
    }

    // Poll on the Unity thread. An HTTP continuation must never touch a native
    // profile or an inventory object after a menu change or plugin unload.
    void Complete(Pending op)
    {
        pending = null;
        closet.busy = false;
        string response = op.Request.GetAwaiter().GetResult();
        var profile = Current;
        if (!Same(profile, op.Profile) || !Same(profile.Customization, op.Live) ||
            !Unchanged(op.Before, op.Live) || Block(profile) != null)
        {
            closet.message = closet.voiceMessage = "页面或外观已改变，请重开仓库核对保存结果";
            return;
        }
        if (op.Action == "list")
        {
            using var doc = JsonDocument.Parse(response);
            var root = doc.RootElement;
            string current = root.GetProperty("current").GetString();
            closet.sounds.Clear();
            foreach (var item in root.GetProperty("voices").EnumerateArray())
            {
                var id = item.GetProperty("id").GetString();
                closet.sounds.Add(new Entry { id = id, label = item.GetProperty("name").GetString(), current = current == id });
            }
            voiceProfile = profile;
            closet.voiceMessage = "可用语音按当前 PMC 阵营筛选";
            log("Workshop voices available=" + closet.sounds.Count);
            return;
        }
        if (response?.Trim() != "OK") throw new InvalidOperationException();
        if (op.Action == "voice")
        {
            var voice = new MongoID(op.Value);
            op.Live[Part.Voice] = voice;
            if (inventory && inventory.isActiveAndEnabled) inventory._oldCustomization[Part.Voice] = voice;
            foreach (var row in closet.sounds) row.current = row.id == op.Value;
            closet.voiceMessage = "语音已保存，新建角色实例后生效";
            log("Workshop voice save confirmed");
            return;
        }
        op.Suit.PutOn(op.Live);
        if (inventory && inventory.isActiveAndEnabled)
            foreach (var slot in Saved)
                if (slot != Part.Voice) inventory._oldCustomization[slot] = op.Live[slot];
        RefreshOutfits();
        log("Workshop outfit save confirmed " + op.Value);
        panel?.Chosen(packs[op.Value]);
        Reload(profile);
    }

    void Reload(EFT.Profile profile)
    {
        int count = 0;
        foreach (var (view, request) in views.ToArray())
        {
            if (!view || !view.isActiveAndEnabled || request.Loading?.IsCompleted == false ||
                !Same(request.Visual.Customization, profile.Customization)) continue;
            var visual = new PlayerVisualRepresentation(request.Visual.Info, profile.Customization, request.Visual.Equipment);
            var window = view.GetComponentInParent<InventoryPlayerModelWithStatsWindow>();
            if (window && window._playerModelView == view)
                window.ShowClothingPanel(visual, request.Inventory, false, profile.Info.GameVersion);
            view.Show(visual, request.Inventory, request.Created, request.Update, request.Position, request.Animate);
            count++;
        }
        closet.message = count == 0 ? "外观已确认，请返回总览查看" : "正在刷新当前预览";
        Previews.AppearanceChanged();
        log("Workshop PMC views refreshed=" + count);
    }
}
