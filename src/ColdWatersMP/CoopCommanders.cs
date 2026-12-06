// Co-op vs AI: enemy commanders with a personality (host only; the host's game runs the AI).
//
// The game gives every enemy unit the same temperament. With "Mixed commanders" each combat unit gets one of three when it
// first shows up, so a fleet is not predictable: you learn which ship is which by how it fights.
//   Bold:     starts an attack on a weaker contact (CheckToAttackPlayer reads its contact x1.6), reloads 40% faster.
//   Steady:   as the game.
//   Cautious: wants a firmer contact (x0.6), reloads 40% slower, keeps its active sonar off unless it is the fleet's
//             KILLER or HUNTER (it listens); a cautious sub creeps (telegraph 2, a fifth of top speed) until it is in the fight.
//   Reckless: rare (4 in 100). Attacks on almost any contact (x3), reloads twice as fast, full speed once it holds a
//             track, never checks for incoming torpedoes (no evasion, no noisemakers) and never retreats (Raf, 6 Dec).
// Odds: reckless 4%, bold 32%, steady 32%, cautious 32%.
// The hooks only scale what the game already decides: the contact strength in CheckToAttackPlayer (both of its random
// tests read decibelsLastDetected / decibelsTotalDetected), the time a shot adds to Enemy_Torpedo.enemyTorpedoTimer, and
// VesselAI.SwitchToActiveSonar.
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    public static class CoopCommanders
    {
        public static int Mode = 1; // 0 as the game, 1 mixed
        public static readonly string[] ModeNames = { "As the game", "Mixed" };
        public enum Kind { Steady, Bold, Cautious, Reckless }
        static readonly Dictionary<VesselAI, Kind> _kind = new Dictionary<VesselAI, Kind>();
        static readonly System.Random _rnd = new System.Random();
        public static int Blocked, Faster, Slower, Capped, Flank, Ignored;
        static readonly HashSet<VesselAI> _charging = new HashSet<VesselAI>();

        public static void Reset() { _kind.Clear(); _charging.Clear(); _chargeUntil.Clear(); Steers = 0; _escortAt.Clear(); EscortTurns = 0; Blocked = Faster = Slower = Capped = Flank = Ignored = 0; }

        static bool On { get { return Mode == 1 && CoopMatch.On && Duel.Session != null && Duel.Session.IsHost; } }

        public static Kind Of(VesselAI ai)
        {
            if (!On || ai == null || ai.parentVessel == null || !Duel.IsHostile(ai.parentVessel) || !Duel.IsCombatant(ai.parentVessel)) return Kind.Steady;
            Kind k;
            if (_kind.TryGetValue(ai, out k)) return k;
            int r = _rnd.Next(100); // reckless is rare: 4 in 100 units
            k = r < 4 ? Kind.Reckless : r < 36 ? Kind.Bold : r < 68 ? Kind.Steady : Kind.Cautious;
            _kind[ai] = k;
            Duel.Log("Co-op AI commander: " + ai.parentVessel.databaseshipdata.shipclass + " [" + ai.parentVessel.vesselListIndex + "] is " + k.ToString().ToLower());
            return k;
        }

        static float Eagerness(Kind k) { return k == Kind.Reckless ? 3f : k == Kind.Bold ? 1.6f : k == Kind.Cautious ? 0.6f : 1f; }
        static float Reload(Kind k) { return k == Kind.Reckless ? 0.5f : k == Kind.Bold ? 0.6f : k == Kind.Cautious ? 1.4f : 1f; }

        /// <summary>In the fight: leads an attack, is attacking, or has a torpedo after it.</summary>
        static bool InCombat(VesselAI ai)
        {
            return ai.attackRole == "KILLER" || ai.attackRole == "HUNTER" || ai.attackingPlayer || ai.takingAction == 1 || ai.torpedoThreat != null || ai.threatingTorpedo != null;
        }

        // ---------- speed (CombatAI.AIAdjustTelegraph: 1 stop .. 6 full; engine = (telegraph-1)/5 of top speed) ----------
        /// <summary>Cautious subs creep (telegraph 2, a fifth of top speed) until they are in the fight. Reckless units go to
        /// full speed once they hold a track.</summary>
        public static void Telegraph(Vessel v, ref int telegraph)
        {
            if (!On || v == null || v.vesselai == null) return;
            VesselAI ai = v.vesselai;
            Kind k = Of(ai);
            if (k == Kind.Cautious && v.isSubmarine && telegraph > 2 && !InCombat(ai)) { telegraph = 2; Capped++; return; }
            if (k == Kind.Reckless && ai.sensordata != null && (ai.sensordata.playerDetected || InCombat(ai)) && telegraph > 1)
            {
                if (telegraph < 6) Flank++;
                telegraph = 6;
                if (_charging.Add(ai)) Duel.Log("Co-op AI: reckless " + v.databaseshipdata.shipclass + " [" + v.vesselListIndex + "] charges at full speed");
            }
        }

        static readonly Dictionary<VesselAI, float> _chargeUntil = new Dictionary<VesselAI, float>();
        public static int Steers;
        /// <summary>A reckless unit that has held a track keeps attacking (takingAction 1: VesselAI.FixedUpdate steers it at
        /// its last known target position) for 2 min after it loses the track, as a KILLER.</summary>
        static void Charge(VesselAI ai)
        {
            if (ai.sensordata == null) return;
            if (ai.sensordata.playerDetected)
            {
                _chargeUntil[ai] = Time.time + 120f;
                // straight at the target it hears (the game steers an attacker at an attack position off the target)
                Vessel tgt = Coop.TargetOf(ai);
                if (tgt != null && !tgt.isSinking) ai.sensordata.lastKnownTargetPosition = tgt.transform.position;
            }
            float until;
            if (!_chargeUntil.TryGetValue(ai, out until) || Time.time > until) return;
            if (ai.attackRole != "KILLER" && ai.attackRole != "HUNTER") ai.attackRole = "KILLER";
            if (ai.takingAction != 1) { ai.takingAction = 1; Steers++; }
        }
        static float _tickAt;
        /// <summary>Host, every second: the sub AI sets its telegraph directly too (VesselAI.SubmarineAI, SubmarineAI_EM), so the
        /// speed rules are also checked here.</summary>
        public static void Tick()
        {
            bool esc = CoopSettings.Escorts && CoopMatch.On && Duel.Session != null && Duel.Session.IsHost;
            if ((!On && !esc) || Time.time < _tickAt) return;
            _tickAt = Time.time + 1f;
            CombatAI c = UIFunctions.globaluifunctions != null ? UIFunctions.globaluifunctions.combatai : null;
            Vessel[] ev = GameDataManager.enemyvesselsonlevel;
            if (c == null || ev == null) return;
            foreach (Vessel v in ev)
            {
                if (v == null || v.isSinking || v.vesselai == null || v.vesselmovement == null || !Duel.IsHostile(v) || !Duel.IsCombatant(v)) continue;
                if (esc) Escort(v, c);
                if (!On) continue;
                if (Of(v.vesselai) == Kind.Reckless) Charge(v.vesselai);
                int t = v.vesselmovement.telegraphValue, want = t;
                Telegraph(v, ref want);
                if (want != t) c.AIAdjustTelegraph(v, want);
            }
        }

        // ---------- escorts face the threat ----------
        // When a surface ship begins an attack, the game sets every other surface ship to takingAction 2 with actionPosition =
        // the attack position, and VesselAI.FixedUpdate steers action 2 with its STERN to that position (LookAt + 180): the
        // escorts turn away, with the sub in their baffles (-300 in SonarCheck) and so deaf to it (Raf, 6 Dec: "the AI turns
        // its back to you"). Option Escorts: an escort with a sonar (not actDefensively, not a cautious commander) instead gets
        // takingAction 5 (bow to listenPosition, CompleteAction there or when actionTimeToFinish runs out): a point up to
        // 3000 yd towards the attack, at telegraph 3 (40% of top speed, quiet enough to listen), for 60-120 s.
        static readonly Dictionary<VesselAI, float> _escortAt = new Dictionary<VesselAI, float>();
        public static int EscortTurns;
        static void Escort(Vessel v, CombatAI c)
        {
            VesselAI ai = v.vesselai;
            if (ai.takingAction != 2 || v.isSubmarine || ai.actDefensively || ai.isNeutral) return;
            if (ai.attackRole == "KILLER" || ai.attackRole == "HUNTER") return;
            if (v.databaseshipdata == null || (v.databaseshipdata.passiveSonarID == -1 && v.databaseshipdata.activeSonarID == -1)) return;
            if (Of(ai) == Kind.Cautious) return; // a cautious commander keeps the game's way: away from the sub
            float at; if (_escortAt.TryGetValue(ai, out at) && Time.time - at < 30f) return;
            Vector3 d = ai.actionPosition - v.transform.position; d.y = 0f;
            float units = d.magnitude; if (units < 1f || !NanGuard.Ok(ai.actionPosition)) return;
            float max = 3000f / GameDataManager.yardsScale;
            Vector3 p = v.transform.position + d.normalized * Mathf.Min(units, max); p.y = v.transform.position.y;
            Vector3 f = v.transform.forward; f.y = 0f;
            float off = Vector3.Angle(f, d);
            _escortAt[ai] = Time.time;
            ai.listenPosition = p;
            ai.takingAction = 5;
            ai.actionTimeToFinish = Random.Range(60f, 120f);
            c.AIAdjustTelegraph(v, Mathf.Min(3, v.damagesystem != null ? v.damagesystem.maxTelegraph : 3));
            EscortTurns++;
            Duel.Log("Co-op AI: " + v.databaseshipdata.shipclass + " [" + v.vesselListIndex + "] turns to face the threat instead of away (bow " + off.ToString("F0") + " deg off it, " + (units * GameDataManager.yardsScale).ToString("F0") + " yd)");
        }

        /// <summary>A reckless commander pays no attention to torpedoes (no evasion, no noisemakers) and never retreats.</summary>
        public static bool Heeds(VesselAI ai)
        {
            if (!On || ai == null || Of(ai) != Kind.Reckless) return true;
            Ignored++;
            return false;
        }

        // ---------- CheckToAttackPlayer: contact strength as this commander weighs it ----------
        public struct Saved { public SensorData Sd; public float Last, Total; }
        public static Saved BeforeCheck(Vessel v)
        {
            Saved s = new Saved();
            if (!On || v == null || v.vesselai == null || v.vesselai.sensordata == null) return s;
            float f = Eagerness(Of(v.vesselai));
            if (f == 1f) return s;
            SensorData sd = v.vesselai.sensordata;
            s.Sd = sd; s.Last = sd.decibelsLastDetected; s.Total = sd.decibelsTotalDetected;
            sd.decibelsLastDetected *= f; sd.decibelsTotalDetected *= f;
            return s;
        }
        public static void AfterCheck(Saved s)
        {
            if (s.Sd == null) return;
            // the game adds to the total only in SonarCheck, not here: put back what it was
            s.Sd.decibelsLastDetected = s.Last; s.Sd.decibelsTotalDetected = s.Total;
        }

        // ---------- reload: the time a shot adds to the launcher's timer ----------
        public static void AfterShot(Enemy_Torpedo et, float before)
        {
            if (!On || et == null) return;
            VesselAI ai = Coop.AiOf(et);
            if (ai == null) return;
            float f = Reload(Of(ai));
            float added = et.enemyTorpedoTimer - before;
            if (f == 1f || added <= 0f) return;
            et.enemyTorpedoTimer = before + added * f;
            if (f < 1f) Faster++; else Slower++;
        }

        // ---------- active sonar ----------
        public static bool MayPing(VesselAI ai)
        {
            if (!On || ai == null) return true;
            if (Of(ai) != Kind.Cautious) return true;
            if (ai.attackRole == "KILLER" || ai.attackRole == "HUNTER") return true;
            Blocked++;
            return false;
        }

        /// <summary>Dev key (Ctrl+Shift+F5, co-op host): the nearest enemy combat unit gets a reckless commander.</summary>
        public static void DevRecklessNearest()
        {
            if (!On) { Duel.Log("dev reckless: co-op host with Mixed commanders only"); return; }
            Vessel me = GameDataManager.playervesselsonlevel[0], best = null; float bd = float.MaxValue;
            foreach (Vessel v in GameDataManager.enemyvesselsonlevel)
            {
                if (v == null || v.isSinking || v.vesselai == null || !Duel.IsHostile(v) || !Duel.IsCombatant(v)) continue;
                float d = Vector3.Distance(v.transform.position, me.transform.position) * (v.vesselai.sensordata != null && v.vesselai.sensordata.playerDetected ? 1f : 100f); // one holding a track first
                if (d < bd) { bd = d; best = v; }
            }
            if (best == null) return;
            _kind[best.vesselai] = Kind.Reckless;
            Duel.Log("dev: " + best.databaseshipdata.shipclass + " [" + best.vesselListIndex + "] is now reckless");
        }

        public static string Summary()
        {
            int b = 0, s = 0, c = 0, x = 0;
            foreach (Kind k in _kind.Values) { if (k == Kind.Bold) b++; else if (k == Kind.Cautious) c++; else if (k == Kind.Reckless) x++; else s++; }
            return "commanders bold " + b + ", steady " + s + ", cautious " + c + ", reckless " + x + "; reloads faster " + Faster + ", slower " + Slower + "; pings held back " + Blocked + "; sub speed capped " + Capped + "; reckless to full " + Flank + ", kept on the attack " + Steers + ", torpedo checks skipped " + Ignored + "; escorts turned to the threat " + EscortTurns;
        }
    }

    [HarmonyPatch(typeof(CombatAI), "CheckToAttackPlayer")]
    static class Patch_CoopCommanders_Check
    {
        static void Prefix(Vessel activeVessel, out CoopCommanders.Saved __state) { __state = new CoopCommanders.Saved(); try { __state = CoopCommanders.BeforeCheck(activeVessel); } catch (System.Exception) { } }
        static System.Exception Finalizer(System.Exception __exception, CoopCommanders.Saved __state) { try { CoopCommanders.AfterCheck(__state); } catch (System.Exception) { } return __exception; }
    }

    [HarmonyPatch(typeof(Enemy_Torpedo), "FireTorpedo")]
    static class Patch_CoopCommanders_Reload
    {
        static void Prefix(Enemy_Torpedo __instance, out float __state) { __state = __instance != null ? __instance.enemyTorpedoTimer : 0f; }
        static void Postfix(Enemy_Torpedo __instance, float __state) { try { CoopCommanders.AfterShot(__instance, __state); } catch (System.Exception) { } }
    }

    [HarmonyPatch(typeof(CombatAI), "AIAdjustTelegraph")]
    static class Patch_CoopCommanders_Speed
    {
        static void Prefix(Vessel activeVessel, ref int telegraphValue) { try { CoopCommanders.Telegraph(activeVessel, ref telegraphValue); } catch (System.Exception) { } }
    }

    [HarmonyPatch(typeof(VesselAI), "CheckTorpedoes")]
    static class Patch_CoopCommanders_NoEvade
    {
        static bool Prefix(VesselAI __instance) { try { return CoopCommanders.Heeds(__instance); } catch (System.Exception) { return true; } }
    }

    [HarmonyPatch(typeof(VesselAI), "EvadeTorpedo")]
    static class Patch_CoopCommanders_NoEvade2
    {
        static bool Prefix(VesselAI __instance) { try { return CoopCommanders.Heeds(__instance); } catch (System.Exception) { return true; } }
    }

    [HarmonyPatch(typeof(CombatAI), "Retreat")]
    static class Patch_CoopCommanders_NoRetreat
    {
        static bool Prefix(Vessel activeVessel) { try { return activeVessel == null || CoopCommanders.Heeds(activeVessel.vesselai); } catch (System.Exception) { return true; } }
    }

    [HarmonyPatch(typeof(VesselAI), "SwitchToActiveSonar")]
    static class Patch_CoopCommanders_Ping
    {
        static bool Prefix(VesselAI __instance) { try { return CoopCommanders.MayPing(__instance); } catch (System.Exception) { return true; } }
    }
}
