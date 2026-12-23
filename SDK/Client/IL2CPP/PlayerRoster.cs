using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Visual;
using UnityEngine;

namespace CharacterBridge;

// Read only equipped skin roots. Never walk every renderer in a raid or claim
// matching clothing under UI previews, dropped equipment or corpses.
internal sealed class PlayerRoster
{
    static readonly EBodyModelPart[] parts = { EBodyModelPart.Head, EBodyModelPart.Body, EBodyModelPart.Feet, EBodyModelPart.Hands };

    sealed class Member
    {
        internal readonly LoddedSkin[] roots = new LoddedSkin[parts.Length];
        internal readonly List<SkinnedMeshRenderer> skins = new();
        internal Player player;
        internal int seen;
        internal bool dirty = true;
    }

    readonly Dictionary<PlayerBody, Member> members = new();
    readonly Dictionary<SkinnedMeshRenderer, PlayerBody> owners = new();
    readonly List<PlayerBody> expired = new();
    readonly Action<SkinnedMeshRenderer, bool> observe;
    readonly Action<string> log;
    GameWorld world;
    long next;
    int generation;
    bool reported;
    bool localReady;
    EPointOfView localView;

    internal PlayerRoster(Action<SkinnedMeshRenderer, bool> observe, Action<string> log)
    {
        this.observe = observe;
        this.log = log;
    }

    internal GameWorld World => world;
    internal bool InWorld => world;
    internal bool IsWorld(GameWorld current) => world == current;
    internal bool Tracked(PlayerBody body) => members.ContainsKey(body);
    internal bool Owns(SkinnedMeshRenderer skin) => owners.ContainsKey(skin);
    internal bool? Ready(SkinnedMeshRenderer skin) => Owns(skin);
    internal Player Actor(SkinnedMeshRenderer skin) =>
        owners.TryGetValue(skin, out var body) && members.TryGetValue(body, out var member) ? member.player : null;
    // The game issues FreeCamera while drawing the local third-person body.
    // Unknown future modes must not move the first-person controller.
    internal static bool ExternalView(EPointOfView view) =>
        view is EPointOfView.ThirdPerson or EPointOfView.FreeCamera;

    internal bool LocalFirstPerson(SkinnedMeshRenderer skin)
    {
        var player = Actor(skin);
        return player && player.IsYourPlayer && player.PointOfView == EPointOfView.FirstPerson &&
            BridgePlugin.Workshop?.stage?.Showing(player) != true;
    }

    internal void End(GameWorld current)
    {
        if (world != current) return;
        Clear();
        log("Player roster disposed");
    }

    internal void Changed(PlayerBody body)
    {
        if (body && members.TryGetValue(body, out var member)) member.dirty = true;
        next = 0;
    }

    void RemoveSkins(PlayerBody body, Member member)
    {
        foreach (var skin in member.skins)
            if (owners.TryGetValue(skin, out var owner) && owner == body) owners.Remove(skin);
        member.skins.Clear();
    }

    void UpdateBody(Player player, PlayerBody body)
    {
        if (!members.TryGetValue(body, out var member))
            members.Add(body, member = new Member());
        member.dirty |= member.player != player;
        member.player = player;
        var slots = body.BodySkins;
        for (int i = 0; i < parts.Length; ++i)
        {
            LoddedSkin root = null;
            if (slots != null) slots.TryGetValue(parts[i], out root);
            if (root == member.roots[i]) continue;
            member.roots[i] = root;
            member.dirty = true;
        }
        if (!member.dirty)
        {
            member.seen = generation;
            // A verified bundle may arrive later than the original skin notification.
            foreach (var skin in member.skins) if (skin) observe(skin, false);
            return;
        }
        RemoveSkins(body, member);
        foreach (var root in member.roots)
        {
            if (!root) continue;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin) continue;
                owners[skin] = body;
                member.skins.Add(skin);
                observe(skin, true);
            }
        }
        member.dirty = false;
        member.seen = generation;
    }

    void Read(Player player)
    {
        if (!player) return;
        try
        {
            if (!player.gameObject.activeInHierarchy || player.HealthController?.IsAlive != true) return;
            var body = player.PlayerBody;
            if (body && body.gameObject.activeInHierarchy) UpdateBody(player, body);
        }
        catch (Exception error)
        {
            if (!reported) log("Skipped player during roster update: " + error);
            reported = true;
        }
    }

    internal void Tick()
    {
        long now = Environment.TickCount64;
        if (now < next) return;
        next = now + 1000;
        try
        {
            var current = Singleton<GameWorld>.Instance;
            if (world != current || !current && members.Count != 0)
            {
                Clear();
                world = current;
                log(current ? "Player roster active" : "Player roster released");
            }
            if (!current) return;
            ++generation;
            var local = current.MainPlayer;
            Read(local);
            if (local && local.PlayerBody && members.TryGetValue(local.PlayerBody, out var member) &&
                member.seen == generation)
            {
                var view = local.PointOfView;
                if (!localReady || view != localView)
                    log($"Player roster local view={view} skins={member.skins.Count}");
                localReady = true;
                localView = view;
            }
            else localReady = false;
            var players = current.AllAlivePlayersList;
            int count = players?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                var player = players[i];
                if (player != local) Read(player);
            }
            foreach (var pair in members)
                if (pair.Value.seen != generation) expired.Add(pair.Key);
            foreach (var key in expired)
                if (members.Remove(key, out var old)) RemoveSkins(key, old);
        }
        catch (Exception error)
        {
            if (!reported) log("Player roster unavailable: " + error);
            reported = true;
            members.Clear();
            owners.Clear();
        }
        finally { expired.Clear(); }
    }

    internal void Clear()
    {
        members.Clear();
        owners.Clear();
        expired.Clear();
        next = 0;
        world = null;
        localReady = reported = false;
    }
}
