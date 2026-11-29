// Cold Waters MP - helicopter rearm time (Raf, 29 Nov). C# 5 / .NET 3.5.
// DotMod rearms a player helicopter in full the moment it lands: WaitOnDeck.OnEnter calls UnloadAircraft (weapons back
// to the ship's stores) and RearmAircraft (a full load from the stores). In a duel, a helicopter that has dropped a
// weapon since its last full load now keeps what it still carries when it lands, and is rearmed in full after
// ReloadMinutes on deck (game time: time compression speeds it up). If it takes off before that, it goes with what it
// has and the wait starts again at its next landing. Single player is unchanged.
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    public static class HeloRearm
    {
        public const float ReloadMinutes = 20f, NoticeMinutes = 5f;
        static readonly Dictionary<DotModPlayerAircraft, float> _notice = new Dictionary<DotModPlayerAircraft, float>(); // next "minutes left" message

        static readonly HashSet<DotModPlayerAircraft> _used = new HashSet<DotModPlayerAircraft>();   // dropped a weapon since its last full load
        static readonly Dictionary<DotModPlayerAircraft, float> _due = new Dictionary<DotModPlayerAircraft, float>(); // on deck, full load at this Time.time
        static DotModPlayerAircraft _holding;  // inside WaitOnDeck.OnEnter for a used helicopter: keep its load
        static bool _rearming;                 // our own full rearm

        public static void Reset() { _used.Clear(); _due.Clear(); _notice.Clear(); _holding = null; _rearming = false; }

        static int Carried(DotModPlayerAircraft a)
        {
            int n = 0;
            if (a != null && a.weaponCounts != null) foreach (int c in a.weaponCounts) n += c;
            return n;
        }

        public static void AfterDrop(DotModPlayerAircraft a, int before)
        {
            if (!Duel.InDuel || a == null || Carried(a) >= before) return;
            if (_used.Add(a)) Duel.Log("~Helicopter dropped a weapon: next landing keeps its load, full rearm " + ReloadMinutes.ToString("F0") + " min after landing");
        }

        public static void BeforeLanding(DotModPlayerAircraft a)
        {
            _holding = null;
            if (!Duel.InDuel || a == null || !_used.Contains(a)) return;
            _holding = a;
            _due[a] = Time.time + ReloadMinutes * 60f;
            _notice.Remove(a);
            Duel.Log("Helicopter landed with " + Carried(a) + " weapon(s): full rearm in " + ReloadMinutes.ToString("F0") + " min (game time)");
            Say("Helicopter on deck with " + Carried(a) + " weapon(s) left; rearming takes " + ReloadMinutes.ToString("F0") + " minutes");
        }

        public static void AfterLanding() { _holding = null; }

        /// <summary>Prefix for UnloadAircraft and RearmAircraft: false keeps the helicopter's load.</summary>
        public static bool AllowLoadoutChange(DotModPlayerAircraft a) { return _rearming || a == null || a != _holding; }

        public static void Update()
        {
            if (_due.Count == 0) return;
            List<DotModPlayerAircraft> done = null;
            foreach (KeyValuePair<DotModPlayerAircraft, float> kv in _due)
            {
                DotModPlayerAircraft a = kv.Key;
                if (a == null) { if (done == null) done = new List<DotModPlayerAircraft>(); done.Add(a); continue; }
                string state = a.State;
                if (state != "WaitOnDeck")
                {
                    // took off (or went to the hangar) before the rearm was done: it goes with what it has
                    if (done == null) done = new List<DotModPlayerAircraft>(); done.Add(a);
                    Duel.Log("~Helicopter left the deck (" + state + ") before its rearm was done, " + Carried(a) + " weapon(s) aboard");
                    continue;
                }
                if (Time.time < kv.Value)
                {
                    // every NoticeMinutes: the time left (Raf, 29 Nov)
                    float next;
                    if (!_notice.TryGetValue(a, out next)) next = kv.Value - ReloadMinutes * 60f + NoticeMinutes * 60f;
                    if (Time.time >= next)
                    {
                        int left = Mathf.CeilToInt((kv.Value - Time.time) / 60f);
                        Say("Helicopter rearming: " + left + " minute" + (left == 1 ? "" : "s") + " left");
                        next += NoticeMinutes * 60f;
                    }
                    _notice[a] = next;
                    continue;
                }
                if (done == null) done = new List<DotModPlayerAircraft>(); done.Add(a);
                _rearming = true;
                try { a.UnloadAircraft(); a.RearmAircraft(); _used.Remove(a); }
                catch (System.Exception ex) { Duel.Log("~Helicopter rearm failed: " + ex.Message); }
                finally { _rearming = false; }
                Duel.Log("Helicopter rearmed: " + Carried(a) + " weapon(s)");
                Say("Helicopter rearmed and ready (" + Carried(a) + " weapons)");
            }
            if (done != null) foreach (DotModPlayerAircraft a in done) { _due.Remove(a); _notice.Remove(a); }
        }

        static void Say(string what)
        {
            try { PlayerFunctions pf = UIFunctions.globaluifunctions.playerfunctions; pf.PlayerMessage(what, pf.messageLogColors["XO"], "CWMP"); }
            catch (System.Exception) { }
        }
    }

    [HarmonyPatch(typeof(DotModPlayerAircraft), "DropWeapon")]
    static class Patch_HeloDropWeapon_Rearm
    {
        static void Prefix(DotModPlayerAircraft __instance, out int __state)
        {
            __state = 0;
            try { if (__instance.weaponCounts != null) foreach (int c in __instance.weaponCounts) __state += c; } catch (System.Exception) { }
        }
        static void Postfix(DotModPlayerAircraft __instance, int __state) { try { HeloRearm.AfterDrop(__instance, __state); } catch (System.Exception) { } }
    }

    [HarmonyPatch(typeof(WaitOnDeck), "OnEnter")]
    static class Patch_WaitOnDeck_Rearm
    {
        static void Prefix(DotModPlayerAircraft ___aircraft) { try { HeloRearm.BeforeLanding(___aircraft); } catch (System.Exception) { } }
        static void Postfix() { HeloRearm.AfterLanding(); }
    }

    [HarmonyPatch(typeof(DotModPlayerAircraft), "UnloadAircraft")]
    static class Patch_HeloUnload_Rearm
    {
        static bool Prefix(DotModPlayerAircraft __instance) { return HeloRearm.AllowLoadoutChange(__instance); }
    }

    [HarmonyPatch(typeof(DotModPlayerAircraft), "RearmAircraft")]
    static class Patch_HeloRearm_Rearm
    {
        static bool Prefix(DotModPlayerAircraft __instance) { return HeloRearm.AllowLoadoutChange(__instance); }
    }
}
