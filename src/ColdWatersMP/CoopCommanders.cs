// Co-op vs AI: enemy commanders with a personality (host only; the host's game runs the AI).
//
// The game gives every enemy unit the same temperament. With "Mixed commanders" each combat unit gets one of three when it
// first shows up, so a fleet is not predictable: you learn which ship is which by how it fights.
//   Bold:     starts an attack on a weaker contact (CheckToAttackPlayer reads its contact x1.6), reloads 40% faster.
//   Steady:   as the game.
//   Cautious: wants a firmer contact (x0.6), reloads 40% slower, keeps its active sonar off unless it is the fleet's
//             KILLER or HUNTER (it listens).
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
        public enum Kind { Steady, Bold, Cautious }
        static readonly Dictionary<VesselAI, Kind> _kind = new Dictionary<VesselAI, Kind>();
        static readonly System.Random _rnd = new System.Random();
        public static int Blocked, Faster, Slower;

        public static void Reset() { _kind.Clear(); Blocked = Faster = Slower = 0; }

        static bool On { get { return Mode == 1 && CoopMatch.On && Duel.Session != null && Duel.Session.IsHost; } }

        public static Kind Of(VesselAI ai)
        {
            if (!On || ai == null || ai.parentVessel == null || !Duel.IsHostile(ai.parentVessel) || !Duel.IsCombatant(ai.parentVessel)) return Kind.Steady;
            Kind k;
            if (_kind.TryGetValue(ai, out k)) return k;
            int r = _rnd.Next(3);
            k = r == 0 ? Kind.Bold : r == 1 ? Kind.Steady : Kind.Cautious;
            _kind[ai] = k;
            Duel.Log("Co-op AI commander: " + ai.parentVessel.databaseshipdata.shipclass + " [" + ai.parentVessel.vesselListIndex + "] is " + k.ToString().ToLower());
            return k;
        }

        static float Eagerness(Kind k) { return k == Kind.Bold ? 1.6f : k == Kind.Cautious ? 0.6f : 1f; }
        static float Reload(Kind k) { return k == Kind.Bold ? 0.6f : k == Kind.Cautious ? 1.4f : 1f; }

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

        public static string Summary()
        {
            int b = 0, s = 0, c = 0;
            foreach (Kind k in _kind.Values) { if (k == Kind.Bold) b++; else if (k == Kind.Cautious) c++; else s++; }
            return "commanders bold " + b + ", steady " + s + ", cautious " + c + "; reloads faster " + Faster + ", slower " + Slower + "; pings held back " + Blocked;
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

    [HarmonyPatch(typeof(VesselAI), "SwitchToActiveSonar")]
    static class Patch_CoopCommanders_Ping
    {
        static bool Prefix(VesselAI __instance) { try { return CoopCommanders.MayPing(__instance); } catch (System.Exception) { return true; } }
    }
}
