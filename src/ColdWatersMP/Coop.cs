// Cold Waters MP - co-op against the AI, step 1: one game, no network (docs/COOP.md, "Findings 6 Dec").
// Question: will the game's AI detect, close and shoot at a vessel that is not the player? A dev key (DevKeys on, single
// mission, not in a duel) turns one of the mission's own vessels into a stand-in "partner": AI off, parked. From then on:
// - Hearing: after the game's sonar check, the check runs a second time with "the player" replaced by the partner
//   (a transpiler swaps every playervesselsonlevel[0] read in SensorManager.SonarCheck for Coop.SonarPlayer()). Each AI
//   unit keeps two tracks, one per target (the game's own SensorData fields, stored as copies); the unit acts on the
//   partner's track when it hears the partner and not the player, or the partner louder (or always, in "deaf" mode).
//   The second pass must not touch the player's own picture: the sensor manager's fields are saved and put back, and
//   the player-side calls (new contact, TMA, map display, messages) are skipped during it.
// - Attacking: while a unit acts on the partner's track, its VesselAI/CombatAI/weapon updates run with "the player"
//   (playervesselsonlevel[0] and VesselAI.playerVessel) set to the partner, and put back right after.
// Two-player co-op only for now (Raf, 6 Dec): one partner, the louder track wins. C# 5 / .NET 3.5.
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    public static class Coop
    {
        public static Vessel Partner;        // the stand-in second player (step 1: one of the mission's vessels, AI off)
        public static bool Deaf;             // dev: the AI ignores the player's track entirely
        public static bool InPass;           // the partner's sonar pass is running
        static Vessel _sonarPlayer;          // who "the player" is in SonarCheck right now (null: the real player)
        static int _partnerIndex = -1;
        static SensorManager _sm;

        static readonly FieldInfo[] SdFields = typeof(SensorData).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        static readonly FieldInfo[] SmFields = typeof(SensorManager).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        static readonly MethodInfo SonarCheckMethod = AccessTools.Method(typeof(SensorManager), "SonarCheck");

        class Unit { public object[] Player, Partner; public bool OnPartner; public bool LoggedHeard; }
        static readonly Dictionary<VesselAI, Unit> _units = new Dictionary<VesselAI, Unit>();

        static void Log(string s) { Duel.Log("Co-op test: " + s); }

        public static bool Active
        {
            get { return Partner != null && !Partner.isSinking && !Duel.InDuel && GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 && GameDataManager.playervesselsonlevel[0] != null; }
        }

        /// <summary>SonarCheck's "the player" (transpiler).</summary>
        public static Vessel SonarPlayer() { return _sonarPlayer != null ? _sonarPlayer : GameDataManager.playervesselsonlevel[0]; }

        // ---------- dev keys ----------
        /// <summary>Ctrl+F4: the next vessel of the mission becomes the partner (AI off).</summary>
        public static void CycleStandIn()
        {
            Vessel[] e = GameDataManager.enemyvesselsonlevel;
            if (Duel.InDuel || e == null || e.Length == 0 || GameDataManager.playervesselsonlevel == null) { Log("not in a single mission"); return; }
            if (Partner != null && Partner.vesselai != null) { Partner.vesselai.enabled = true; foreach (MonoBehaviour mb in Partner.GetComponentsInChildren<MonoBehaviour>(true)) { string n = mb.GetType().Name; if (n.StartsWith("Enemy_") || n == "VesselAINav") mb.enabled = true; } }
            int start = _partnerIndex;
            for (int k = 1; k <= e.Length; k++)
            {
                int i = (start + k + e.Length) % e.Length;
                if (e[i] == null || e[i].isSinking || e[i].vesselai == null || e[i].vesselai.isNeutral) continue;
                _partnerIndex = i; Partner = e[i];
                Duel.AiOff(Partner);
                _units.Clear();
                Vector3 me = GameDataManager.playervesselsonlevel[0].transform.position;
                Log("partner = enemy " + i + " " + Partner.databaseshipdata.shipclass + " (" + Partner.databaseshipdata.shipPrefabName + "), AI off, "
                    + (Vector3.Distance(me, Partner.transform.position) * GameDataManager.yardsScale / 1000f).ToString("F1") + " kyd from you; the AI may now hunt it");
                Say("Co-op test: partner is " + Partner.databaseshipdata.shipclass + " (enemy " + i + ")");
                return;
            }
            Log("no vessel left to use");
        }

        /// <summary>Ctrl+F1: the AI ignores the player (to see it hunt the partner alone).</summary>
        public static float Loud;           // dev: dB added to the partner's noise
        /// <summary>Ctrl+F1 cycles: normal; AI deaf to the player; deaf + partner 25 dB louder.</summary>
        public static void ToggleDeaf()
        {
            if (!Deaf) { Deaf = true; Loud = 0f; } else if (Loud == 0f) Loud = 25f; else { Deaf = false; Loud = 0f; }
            Log("AI deaf to the player: " + Deaf + ", partner noise +" + Loud + " dB"); Say("Co-op test: AI deaf to you " + (Deaf ? "ON" : "OFF") + (Loud > 0f ? ", partner loud" : ""));
        }

        static void Say(string what)
        {
            try { PlayerFunctions pf = UIFunctions.globaluifunctions.playerfunctions; pf.PlayerMessage(what, pf.messageLogColors["Helm"], "CWMP"); } catch (System.Exception) { }
        }

        public static void Reset() { RealPlayer = null; _depth = 0; Partner = null; _partnerIndex = -1; _units.Clear(); Deaf = false; InPass = false; _sonarPlayer = null; }

        // ---------- the partner's sonar pass ----------
        static object[] Save(SensorData sd)
        {
            object[] v = new object[SdFields.Length];
            for (int k = 0; k < SdFields.Length; k++) { object o = SdFields[k].GetValue(sd); System.Array a = o as System.Array; v[k] = a != null ? a.Clone() : o; }
            return v;
        }

        static void Load(SensorData sd, object[] v)
        {
            for (int k = 0; k < SdFields.Length; k++) { object o = v[k]; System.Array a = o as System.Array; SdFields[k].SetValue(sd, a != null ? a.Clone() : o); }
        }

        static object[] Fresh(SensorData sd)
        {
            object[] v = Save(sd);
            for (int k = 0; k < SdFields.Length; k++)
            {
                string n = SdFields[k].Name;
                if (n == "playerDetected" || n == "usingActiveSonar") v[k] = false;
                else if (n == "timeTrackingPlayer" || n == "decibelsTotalDetected" || n == "radarTotalDetected" || n == "decibelsLastDetected" || n == "detectingDecoy") v[k] = 0f;
            }
            return v;
        }

        static bool Heard(object[] v) { for (int k = 0; k < SdFields.Length; k++) if (SdFields[k].Name == "playerDetected") return (bool)v[k]; return false; }
        static float Db(object[] v) { for (int k = 0; k < SdFields.Length; k++) if (SdFields[k].Name == "decibelsTotalDetected") return (float)v[k]; return 0f; }

        /// <summary>SonarCheck prefix: run the partner's pass first, so the normal pass (the player's) writes last.</summary>
        public static void BeforeSonarCheck(SensorManager sm)
        {
            _sm = sm;
            if (InPass || !Active) return;
            Vessel[] e = GameDataManager.enemyvesselsonlevel;
            // Each unit: keep what its AI did with the active track since the last check, then give it the partner's track.
            List<VesselAI> ais = new List<VesselAI>();
            foreach (Vessel v in e)
            {
                if (v == null || v == Partner || v.vesselai == null || v.vesselai.sensordata == null || v.vesselai.isNeutral) continue;
                VesselAI ai = v.vesselai; ais.Add(ai);
                Unit u;
                if (!_units.TryGetValue(ai, out u)) { u = new Unit(); u.Player = Save(ai.sensordata); u.Partner = Fresh(ai.sensordata); _units[ai] = u; }
                else if (u.OnPartner) u.Partner = Save(ai.sensordata);
                else u.Player = Save(ai.sensordata);
                Load(ai.sensordata, u.Partner);
            }
            // The sensor manager's own state (the player's picture, timers, transient flag): saved and put back.
            object[] sm0 = new object[SmFields.Length];
            for (int k = 0; k < SmFields.Length; k++) sm0[k] = Copy(SmFields[k].GetValue(sm));
            bool wasDetected = false;
            try { wasDetected = UIFunctions.globaluifunctions.combatai.playerWasDetected; } catch (System.Exception) { }
            InPass = true; _sonarPlayer = Partner;
            try { SonarCheckMethod.Invoke(sm, null); }
            catch (System.Exception ex) { Log("partner pass failed: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message)); }
            finally
            {
                InPass = false; _sonarPlayer = null;
                for (int k = 0; k < SmFields.Length; k++) Restore(sm, SmFields[k], sm0[k]);
                try { if (!wasDetected) UIFunctions.globaluifunctions.combatai.playerWasDetected = wasDetected || AnyHeard(); } catch (System.Exception) { }
            }
            foreach (VesselAI ai in ais) { Unit u = _units[ai]; u.Partner = Save(ai.sensordata); Load(ai.sensordata, u.Player); }
        }

        static bool AnyHeard() { foreach (Unit u in _units.Values) if (Heard(u.Partner)) return true; return false; }

        /// <summary>SonarCheck postfix (normal pass): each unit acts on the better track.</summary>
        public static void AfterSonarCheck()
        {
            if (InPass || !Active) return;
            foreach (KeyValuePair<VesselAI, Unit> kv in _units)
            {
                VesselAI ai = kv.Key; Unit u = kv.Value;
                if (ai == null || ai.sensordata == null) continue;
                u.Player = Save(ai.sensordata);
                bool hp = Heard(u.Player), hq = Heard(u.Partner);
                bool onPartner = Deaf || (hq && (!hp || Db(u.Partner) > Db(u.Player)));
                if (onPartner != u.OnPartner)
                    Log(Name(ai) + " now acts on the " + (onPartner ? "partner's" : "player's") + " track (partner heard " + hq + " " + Db(u.Partner).ToString("F0") + ", player heard " + hp + " " + Db(u.Player).ToString("F0") + ")");
                if (hq && !u.LoggedHeard) { u.LoggedHeard = true; Log(Name(ai) + " hears the partner at " + Kyd(ai.transform.position, Partner.transform.position) + " kyd"); }
                u.OnPartner = onPartner;
                Load(ai.sensordata, onPartner ? u.Partner : u.Player);
                if (Deaf && !onPartner) { } // (not reached)
            }
        }

        static string Name(VesselAI ai) { try { Vessel v = ai.parentVessel; return v.databaseshipdata.shipclass + " [" + System.Array.IndexOf(GameDataManager.enemyvesselsonlevel, v) + "]"; } catch (System.Exception) { return "?"; } }
        static string Kyd(Vector3 a, Vector3 b) { return (Vector3.Distance(a, b) * GameDataManager.yardsScale / 1000f).ToString("F1"); }

        static object Copy(object o)
        {
            System.Array a = o as System.Array;
            if (a != null) return a.Clone();
            IList l = o as IList;
            if (l != null && o.GetType().IsGenericType) { ArrayList c = new ArrayList(l); return new object[] { l, c }; }
            return o;
        }

        static void Restore(SensorManager sm, FieldInfo f, object saved)
        {
            object now = f.GetValue(sm);
            System.Array a = saved as System.Array;
            object[] pair = saved as object[];
            if (pair != null && pair.Length == 2 && pair[1] is ArrayList && pair[0] is IList)
            {
                IList l = (IList)pair[0]; l.Clear(); foreach (object x in (ArrayList)pair[1]) l.Add(x);
                if (!ReferenceEquals(now, l)) f.SetValue(sm, l);
                return;
            }
            if (a != null && now is System.Array && ((System.Array)now).Length == a.Length && now.GetType() == a.GetType()) { System.Array.Copy(a, (System.Array)now, a.Length); return; }
            if (f.IsInitOnly) return;
            f.SetValue(sm, saved);
        }

        // ---------- attacking: "the player" is the partner while a unit acts on its track ----------
        static readonly FieldInfo PV = AccessTools.Field(typeof(VesselAI), "playerVessel");
        public static Vessel RealPlayer;  // the real player while "the player" is swapped to the partner (null otherwise)
        static int _depth;
        public struct Swap { public bool On; public Vessel Player; public VesselAI Ai; public Vessel AiPlayer; }

        public static Swap Begin(VesselAI ai)
        {
            Swap s = new Swap();
            Unit u;
            if (ai == null || InPass || !Active || !_units.TryGetValue(ai, out u) || !u.OnPartner) return s;
            s.On = true; s.Player = GameDataManager.playervesselsonlevel[0]; s.Ai = ai; s.AiPlayer = (Vessel)PV.GetValue(ai);
            if (_depth++ == 0) RealPlayer = s.Player;
            GameDataManager.playervesselsonlevel[0] = Partner; PV.SetValue(ai, Partner);
            return s;
        }

        public static void End(Swap s)
        {
            if (!s.On) return;
            if (--_depth == 0) RealPlayer = null;
            GameDataManager.playervesselsonlevel[0] = s.Player;
            if (s.Ai != null) PV.SetValue(s.Ai, s.AiPlayer);
        }

        public static VesselAI AiOf(Component c)
        {
            if (c == null) return null;
            Vessel v = c.GetComponentInParent<Vessel>();
            return v != null ? v.vesselai : null;
        }

        // ---------- log ----------
        static float _logAt;
        public static void Tick()
        {
            if (!Active || Time.realtimeSinceStartup < _logAt) return;
            _logAt = Time.realtimeSinceStartup + 15f;
            string s = "";
            foreach (KeyValuePair<VesselAI, Unit> kv in _units)
            {
                VesselAI ai = kv.Key; if (ai == null) continue;
                s += (s.Length > 0 ? "; " : "") + Name(ai) + " " + Kyd(ai.transform.position, Partner.transform.position) + " kyd from partner, track " + (kv.Value.OnPartner ? "partner" : "player")
                    + (ai.sensordata.playerDetected ? " held " + ai.sensordata.decibelsTotalDetected.ToString("F0") : " none") + ", action " + ai.takingAction + (ai.attackingPlayer ? " attacking" : "") + " " + ai.attackRole;
            }
            float nz = 0f; try { if (_sm != null) nz = (float)AccessTools.Method(typeof(SensorManager), "GetVesselNoiseLevel").Invoke(_sm, new object[] { Partner }); } catch (System.Exception) { }
            Log("partner noise " + nz.ToString("F0") + " dB, " + (Partner.damagesystem != null ? "damage " + (Partner.damagesystem.shipCurrentDamagePoints / Partner.damagesystem.shipTotalDamagePoints * 100f).ToString("F0") + "%" : "") + " | " + s);
        }
    }

    [HarmonyPatch(typeof(SensorManager), "SonarCheck")]
    static class Patch_SonarCheck_Coop
    {
        [HarmonyPriority(Priority.First)]
        static void Prefix(SensorManager __instance) { try { Coop.BeforeSonarCheck(__instance); } catch (System.Exception ex) { Duel.Log("~Co-op sonar pass failed: " + ex); } }

        [HarmonyPriority(Priority.Last)]
        static void Postfix() { try { Coop.AfterSonarCheck(); } catch (System.Exception ex) { Duel.Log("~Co-op track choice failed: " + ex.Message); } }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            FieldInfo pv = AccessTools.Field(typeof(GameDataManager), "playervesselsonlevel");
            MethodInfo sp = AccessTools.Method(typeof(Coop), "SonarPlayer");
            List<CodeInstruction> l = new List<CodeInstruction>(code);
            int n = 0;
            for (int i = 0; i + 2 < l.Count; i++)
            {
                if (l[i].opcode == System.Reflection.Emit.OpCodes.Ldsfld && Equals(l[i].operand, pv) && l[i + 1].opcode == System.Reflection.Emit.OpCodes.Ldc_I4_0 && l[i + 2].opcode == System.Reflection.Emit.OpCodes.Ldelem_Ref
                    && l[i + 1].labels.Count == 0 && l[i + 2].labels.Count == 0)
                {
                    l[i].opcode = System.Reflection.Emit.OpCodes.Call; l[i].operand = sp;
                    l[i + 1].opcode = System.Reflection.Emit.OpCodes.Nop; l[i + 1].operand = null;
                    l[i + 2].opcode = System.Reflection.Emit.OpCodes.Nop; l[i + 2].operand = null;
                    n++;
                }
            }
            Duel.Log("Co-op: SonarCheck player reads redirected: " + n);
            return l;
        }
    }

    // The partner's pass must not change the player's picture or post messages.
    [HarmonyPatch(typeof(SensorManager), "ContactDetected")] static class Patch_Coop_Skip1 { static bool Prefix() { return !Coop.InPass; } }
    [HarmonyPatch(typeof(SensorManager), "CheckIfUpgradeContactToMaster")] static class Patch_Coop_Skip2 { static bool Prefix() { return !Coop.InPass; } }
    [HarmonyPatch(typeof(SensorManager), "CheckIfContactLost")] static class Patch_Coop_Skip3 { [HarmonyPriority(Priority.First)] static bool Prefix() { return !Coop.InPass; } }
    [HarmonyPatch(typeof(SensorManager), "SetShipDisplayed")] static class Patch_Coop_Skip4 { static bool Prefix() { return !Coop.InPass; } }
    [HarmonyPatch(typeof(SensorManager), "CalculatePlayerTMA")] static class Patch_Coop_Skip5 { static bool Prefix() { return !Coop.InPass; } }
    [HarmonyPatch(typeof(SensorManager), "SetSignatureData")] static class Patch_Coop_Skip6 { static bool Prefix() { return !Coop.InPass; } }
    [HarmonyPatch(typeof(PlayerFunctions), "PlayerMessage")] static class Patch_Coop_Skip7 { [HarmonyPriority(Priority.First)] static bool Prefix() { return !Coop.InPass; } }

    // Attacking the partner.
    [HarmonyPatch(typeof(VesselAI), "FixedUpdate")]
    static class Patch_Coop_VesselAI
    {
        static void Prefix(VesselAI __instance, out Coop.Swap __state) { __state = Coop.Begin(__instance); }
        static System.Exception Finalizer(System.Exception __exception, Coop.Swap __state) { Coop.End(__state); return __exception; }
    }

    [HarmonyPatch(typeof(CombatAI), "CheckToAttackPlayer")]
    static class Patch_Coop_CheckToAttack
    {
        static void Prefix(Vessel activeVessel, out Coop.Swap __state) { __state = Coop.Begin(activeVessel != null ? activeVessel.vesselai : null); }
        static System.Exception Finalizer(System.Exception __exception, Coop.Swap __state) { Coop.End(__state); return __exception; }
    }

    [HarmonyPatch(typeof(Enemy_Torpedo), "FixedUpdate")]
    static class Patch_Coop_EnemyTorpedo
    {
        static void Prefix(Enemy_Torpedo __instance, out Coop.Swap __state) { __state = Coop.Begin(Coop.AiOf(__instance)); }
        static System.Exception Finalizer(System.Exception __exception, Coop.Swap __state) { Coop.End(__state); return __exception; }
    }
}

namespace ColdWatersMP
{
    [HarmonyPatch(typeof(SensorManager), "GetVesselNoiseLevel")]
    static class Patch_Coop_Loud
    {
        static void Postfix(Vessel activeVessel, ref float __result) { if (Coop.Loud > 0f && activeVessel != null && activeVessel == Coop.Partner) __result += Coop.Loud; }
    }
}

namespace ColdWatersMP
{
    [HarmonyPatch(typeof(Enemy_Torpedo), "FireTorpedo")]
    static class Patch_Coop_FireLog
    {
        static void Postfix(Enemy_Torpedo __instance)
        {
            try
            {
                if (!Coop.Active) return;
                VesselAI ai = Coop.AiOf(__instance);
                Vessel me = GameDataManager.playervesselsonlevel[0];
                Duel.Log("Co-op test: " + (ai != null && ai.parentVessel != null ? ai.parentVessel.databaseshipdata.shipclass : "?") + " fired a torpedo; \"the player\" during the launch: "
                    + (me == Coop.Partner ? "the partner" : "the real player") + ", partner at " + (ai != null ? (Vector3.Distance(ai.transform.position, Coop.Partner.transform.position) * GameDataManager.yardsScale / 1000f).ToString("F1") : "?") + " kyd");
            }
            catch (System.Exception) { }
        }
    }
}

namespace ColdWatersMP
{
    /// <summary>VesselAI.FixedUpdate draws the AI's active-sonar ping on the player's map with DrawPingLine, which aims the
    /// line from "the player" to the pinging vessel. During the swap that was the partner, so the player saw a ping line
    /// at the partner's bearing from his own position (Raf, 6 Dec: pings from the south-east with nothing there). The map
    /// is the real player's: draw it with the real player.</summary>
    [HarmonyPatch(typeof(TacticalMap), "DrawPingLine")]
    static class Patch_Coop_PingLine
    {
        static void Prefix(out Vessel __state)
        {
            __state = null;
            if (Coop.RealPlayer == null) return;
            __state = GameDataManager.playervesselsonlevel[0];
            GameDataManager.playervesselsonlevel[0] = Coop.RealPlayer;
        }
        static System.Exception Finalizer(System.Exception __exception, Vessel __state)
        {
            if (__state != null) GameDataManager.playervesselsonlevel[0] = __state;
            return __exception;
        }
    }
}
