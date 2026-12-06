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
using System.IO;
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
        static bool _loggedMask;

        static readonly FieldInfo[] SdFields = typeof(SensorData).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        static readonly FieldInfo[] SmFields = typeof(SensorManager).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        static readonly MethodInfo SonarCheckMethod = AccessTools.Method(typeof(SensorManager), "SonarCheck");

        class Unit { public object[] Player, Partner; public bool OnPartner; public bool LoggedHeard; public float SwitchedAt = -1000f; public float RawPlayer = -999f, RawPartner = -999f; }
        static readonly Dictionary<VesselAI, Unit> _units = new Dictionary<VesselAI, Unit>();
        static readonly FieldInfo SensorOfContacts = AccessTools.Field(typeof(SensorManager), "sensorOfContacts");

        /// <summary>The unit's signal from "the player" in the pass just run (SensorManager.sensorOfContacts, before the
        /// detection threshold): for the test line.</summary>
        static void Raw(SensorManager sm, bool partner)
        {
            try
            {
                float[] a = sm != null && SensorOfContacts != null ? SensorOfContacts.GetValue(sm) as float[] : null;
                if (a == null) return;
                foreach (KeyValuePair<VesselAI, Unit> kv in _units)
                {
                    if (kv.Key == null || kv.Key.parentVessel == null) continue;
                    int i = kv.Key.parentVessel.vesselListIndex;
                    if (i < 0 || i >= a.Length) continue;
                    if (partner) kv.Value.RawPartner = a[i]; else kv.Value.RawPlayer = a[i];
                }
            }
            catch (System.Exception) { }
        }

        static void Log(string s) { Duel.Log("Co-op test: " + s); }

        public static bool Active
        {
            get { return Partner != null && !Partner.isSinking && (!Duel.InDuel || CoopMatch.On) && (!CoopMatch.On || (Duel.InGame.Count > 0 && !Duel.InGame[0].Sunk && !Duel.InGame[0].Left)) && GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 && GameDataManager.playervesselsonlevel[0] != null; }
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
                try { Partner.vesselmovement.telegraphValue = StandInTelegraph; Partner.vesselmovement.rudderAngle = Vector2.zero; } catch (System.Exception) { } // moving at a steady speed: real flow noise
                _lastDamage = -1f; _sunkLogged = false;
                ClearUnits();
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
        /// <summary>Ctrl+Shift+F4: the partner 600 yd abeam of the player, same depth, heading and speed setting, so the AI's
        /// two tracks can be compared like for like (both should be heard about equally).</summary>
        public static void PartnerBeside()
        {
            if (Partner == null) { CycleStandIn(); if (Partner == null) return; }
            Vessel me = GameDataManager.playervesselsonlevel[0];
            Vector3 p = me.transform.position + me.transform.right * (600f / GameDataManager.yardsScale);
            Partner.transform.position = p; Partner.transform.rotation = me.transform.rotation;
            try { Partner.vesselmovement.telegraphValue = me.vesselmovement.telegraphValue; Partner.vesselmovement.shipSpeed = me.vesselmovement.shipSpeed; } catch (System.Exception) { }
            Log("partner moved 600 yd abeam of you (telegraph " + Partner.vesselmovement.telegraphValue + ")");
            Say("Co-op test: partner beside you");
        }

        /// <summary>Ctrl+Shift+F1: you (and the partner, 600 yd abeam) to 5 kyd from the nearest AI unit, same heading.</summary>
        public static void MoveNear()
        {
            Vessel me = GameDataManager.playervesselsonlevel[0];
            Vessel best = null; float bd = float.MaxValue;
            foreach (Vessel v in GameDataManager.enemyvesselsonlevel)
            {
                if (v == null || v == Partner || v.isSinking || v.vesselai == null || v.vesselai.isNeutral || !Duel.IsCombatant(v) || (CoopMatch.On && !Duel.IsHostile(v))) continue;
                float d = Vector3.Distance(v.transform.position, me.transform.position);
                if (d < bd) { bd = d; best = v; }
            }
            if (best == null) return;
            Vector3 dir = me.transform.position - best.transform.position; dir.y = 0f;
            Vector3 p = best.transform.position + dir.normalized * (5000f / GameDataManager.yardsScale);
            Duel.Teleport(me, p, me.transform.eulerAngles.y);
            Log("you moved to 5 kyd from " + best.databaseshipdata.shipclass);
            if (Partner != null && !CoopMatch.On) PartnerBeside(); // in a co-op match the partner is the other player's own sub
        }

        /// <summary>Ctrl+Shift+F3 (dev): the game's own "truth is out there" switch, every vessel shown on the map (for tests).</summary>
        public static void ToggleTruth()
        {
            try
            {
                SensorManager sm = UIFunctions.globaluifunctions.playerfunctions.sensormanager;
                Traverse f = Traverse.Create(sm).Field("truthIsOutThere");
                bool on = !(bool)f.GetValue();
                f.SetValue(on);
                Log("show every contact (dev): " + on);
                Say("Dev: all contacts " + (on ? "shown" : "normal"));
            }
            catch (System.Exception ex) { Log("show contacts failed: " + ex.Message); }
        }

        /// <summary>Ctrl+Shift+F2 (dev, co-op host): sink the nearest AI enemy (tests the result and the mission end).</summary>
        public static void DevSinkNearest()
        {
            if (!CoopMatch.On || Duel.Session == null || !Duel.Session.IsHost) { Log("dev sink: co-op host only"); return; }
            Vessel me = GameDataManager.playervesselsonlevel[0], best = null; float bd = float.MaxValue;
            foreach (Vessel v in GameDataManager.enemyvesselsonlevel)
            {
                if (v == null || v.isSinking || !Duel.IsHostile(v) || !Duel.IsCombatant(v)) continue; // SinkShip throws on a whale
                float d = Vector3.Distance(v.transform.position, me.transform.position);
                if (d < bd) { bd = d; best = v; }
            }
            if (best == null) { Log("dev sink: no enemy afloat"); return; }
            Compartment c = best.GetComponentInChildren<Compartment>();
            if (c == null) { Log("dev sink: no compartment"); return; }
            try { c.SinkShip(best, true); } catch (System.Exception ex) { Log("dev sink failed: " + ex.Message); return; }
            Log("dev sink: " + best.databaseshipdata.shipclass + " [" + best.vesselListIndex + "] sunk");
        }

        /// <summary>Ctrl+Shift+F11 (dev, co-op): sink our own vessel (tests spectating and the defeat result).</summary>
        public static void DevSinkSelf()
        {
            if (!CoopMatch.On) { Log("dev self-sink: co-op only"); return; }
            Vessel me = GameDataManager.playervesselsonlevel[0];
            Compartment c = me != null ? me.GetComponentInChildren<Compartment>() : null;
            if (c == null || me.isSinking) return;
            try { c.SinkShip(me, true); } catch (System.Exception ex) { Log("dev self-sink failed: " + ex.Message); return; }
            Log("dev self-sink: our vessel sunk");
        }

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

        public static void Reset() { CoopCommanders.Reset(); HeloCtx = null; _heloTarget.Clear(); _teamLogAt.Clear(); TeamKeeps = 0; _roleSnap = null; _exitShown = false; _decidedAt = -1f; CoopSettings.Reset(); CoopMap.Reset(); CoopContacts.Reset(); Ctx = null; ClearUnits(); _attacking.Clear(); Partner = null; _partnerIndex = -1; Deaf = false; InPass = false; _sonarPlayer = null; }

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

        // SensorData also holds the unit's equipment state (sonar on, pinging, towed array out, sonobuoys, waypoints): that is the
        // unit's, not a track's. Each snapshot swap carries it over from the live data, or the partner's copy kept the state of the
        // unit's first check for good (Raf's test 6 Dec: 8 units, the partner never heard once, at 137 dB and 2 kyd behind the player).
        static readonly HashSet<string> EquipNames = new HashSet<string> { "usingPassiveSonar", "usingActiveSonar", "usingTowedArray", "lastDipDetected", "sonobuoys", "sonobuoySonarIDs", "unitWaypoints" };
        static void CopyEquip(object[] from, object[] to)
        {
            for (int k = 0; k < SdFields.Length; k++) if (EquipNames.Contains(SdFields[k].Name)) to[k] = from[k];
        }
        static string Equip(object[] v)
        {
            string s = "";
            for (int k = 0; k < SdFields.Length; k++)
            {
                string n = SdFields[k].Name;
                if ((n == "usingPassiveSonar" || n == "usingActiveSonar" || n == "usingTowedArray") && (bool)v[k]) s += n == "usingPassiveSonar" ? "P" : n == "usingActiveSonar" ? "A" : "T";
            }
            return s.Length > 0 ? s : "0";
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
                if (v == null || v == Partner || v.vesselai == null || v.vesselai.sensordata == null || v.vesselai.isNeutral || (CoopMatch.On && !Duel.IsHostile(v))) continue;
                VesselAI ai = v.vesselai; ais.Add(ai);
                Unit u;
                if (!_units.TryGetValue(ai, out u)) { u = new Unit(); u.Player = Save(ai.sensordata); u.Partner = Fresh(ai.sensordata); _units[ai] = u; }
                else if (u.OnPartner) u.Partner = Save(ai.sensordata);
                else u.Player = Save(ai.sensordata);
                CopyEquip(u.OnPartner ? u.Partner : u.Player, u.Partner); Load(ai.sensordata, u.Partner);
            }
            // The sensor manager's own state (the player's picture, timers, transient flag): saved and put back.
            object[] sm0 = new object[SmFields.Length];
            for (int k = 0; k < SmFields.Length; k++) sm0[k] = Copy(SmFields[k].GetValue(sm));
            bool wasDetected = false;
            try { wasDetected = UIFunctions.globaluifunctions.combatai.playerWasDetected; } catch (System.Exception) { }
            // The game masks a target when a vessel lies on the ray from the listener to it (masking colliders, named by enemy
            // index). The real player has none, but the partner is a mission vessel: its own collider would mask it (signal /3..4;
            // a 139 dB Kilo went unheard at 4 kyd while the player, 134 dB, was heard at 9.5 kyd, 6 Dec). Off for its own pass.
            List<Collider> own = new List<Collider>();
            try
            {
                int mask = sm.maskingLayers.value;
                foreach (Collider c in Partner.GetComponentsInChildren<Collider>()) if (c.enabled && ((1 << c.gameObject.layer) & mask) != 0) { c.enabled = false; own.Add(c); }
                if (!_loggedMask) { _loggedMask = true; Log("partner masking colliders off during its pass: " + own.Count); }
            }
            catch (System.Exception ex) { Log("masking colliders: " + ex.Message); }
            InPass = true; _sonarPlayer = Partner;
            try { SonarCheckMethod.Invoke(sm, null); Raw(sm, true); }
            catch (System.Exception ex) { Log("partner pass failed: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message)); }
            finally
            {
                InPass = false; _sonarPlayer = null;
                foreach (Collider c in own) if (c != null) c.enabled = true;
                for (int k = 0; k < SmFields.Length; k++) Restore(sm, SmFields[k], sm0[k]);
                try { if (!wasDetected) UIFunctions.globaluifunctions.combatai.playerWasDetected = wasDetected || AnyHeard(); } catch (System.Exception) { }
            }
            foreach (VesselAI ai in ais) { Unit u = _units[ai]; u.Partner = Save(ai.sensordata); CopyEquip(u.Partner, u.Player); Load(ai.sensordata, u.Player); }
        }

        static bool AnyHeard() { foreach (Unit u in _units.Values) if (Heard(u.Partner)) return true; return false; }

        /// <summary>SonarCheck postfix (normal pass): each unit acts on the better track.</summary>
        public static void AfterSonarCheck()
        {
            if (InPass || !Active) return;
            Raw(_sm, false);
            foreach (KeyValuePair<VesselAI, Unit> kv in _units)
            {
                VesselAI ai = kv.Key; Unit u = kv.Value;
                if (ai == null || ai.sensordata == null) continue;
                u.Player = Save(ai.sensordata);
                bool hp = Heard(u.Player), hq = Heard(u.Partner);
                // Target choice (2 players): keep the current target while it is still heard; switch when it is lost, or when the
                // other one is at least twice as strong and the last switch is 45 s (game time) ago. Without this the AI flipped
                // between two subs 700 yd apart every check or two (network test 6 Dec).
                bool onPartner;
                if (Deaf) onPartner = true;
                else if (!hp && !hq) onPartner = u.OnPartner;
                else if (hp != hq) onPartner = hq;
                else
                {
                    float cur = u.OnPartner ? Db(u.Partner) : Db(u.Player), oth = u.OnPartner ? Db(u.Player) : Db(u.Partner);
                    bool sw = oth >= 2f * Mathf.Max(cur, 5f) && Time.time - u.SwitchedAt > 45f;
                    onPartner = sw ? !u.OnPartner : u.OnPartner;
                }
                if (onPartner != u.OnPartner) u.SwitchedAt = Time.time;
                if (onPartner != u.OnPartner)
                    Log(Name(ai) + " now acts on the " + (onPartner ? "partner's" : "player's") + " track (partner heard " + hq + " " + Db(u.Partner).ToString("F0") + ", player heard " + hp + " " + Db(u.Player).ToString("F0") + ")");
                if (hq && !u.LoggedHeard) { u.LoggedHeard = true; Log(Name(ai) + " hears the partner at " + Kyd(ai.transform.position, Partner.transform.position) + " kyd"); }
                u.OnPartner = onPartner;
                SetCachedTarget(ai, onPartner ? Partner : GameDataManager.playervesselsonlevel[0]);
                if (onPartner) CopyEquip(u.Player, u.Partner); Load(ai.sensordata, onPartner ? u.Partner : u.Player);
                if (Deaf && !onPartner) { } // (not reached)
            }
        }

        /// <summary>Test line: speed, telegraph, and the angle between the unit's bow and its target (0 bow-on, 180 stern-on).</summary>
        static string Motion(VesselAI ai)
        {
            try
            {
                Vessel v = ai.parentVessel, t = TargetOf(ai);
                Vector3 d = t.transform.position - v.transform.position; d.y = 0f;
                Vector3 f = v.transform.forward; f.y = 0f;
                return (v.vesselmovement.shipSpeed.z * 10f).ToString("F0") + " kt t" + v.vesselmovement.telegraphValue + ", bow " + Vector3.Angle(f, d).ToString("F0") + " deg off its target";
            }
            catch (System.Exception) { return "?"; }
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

        // ---------- attacking: per read site, "the player" means the unit's target ----------
        // The global player (playervesselsonlevel[0]) is never changed (a first version swapped it around whole AI updates;
        // that leaked into the real player's screen: ping lines at the partner's bearing, Raf 6 Dec). Instead, transpilers
        // replace only the reads in the AI's decision code (where to attack, target depth, torpedo lead, attack type) with
        // Coop.Target(). The reads that serve the real player stay as they are: ping line and range-gating icon
        // (VesselAI.FixedUpdate), launch transients and messages (Enemy_Torpedo.FireTorpedo), noisemaker messages, the event
        // camera, the torpedo's target list (all vessels + the real player). Found by walking the AI's call graph with
        // research\cecil-reach.ps1 (6 Dec). VesselAI.playerVessel is the unit's own cache: set to its current target.
        static readonly FieldInfo PV = AccessTools.Field(typeof(VesselAI), "playerVessel");
        public static VesselAI Ctx;   // the AI unit whose code is running (set by prefixes, put back by finalizers)

        /// <summary>"The player" for the AI unit whose code is running: the partner if that unit acts on the partner's track.</summary>
        public static Vessel Target()
        {
            Vessel real = GameDataManager.playervesselsonlevel[0];
            if (HeloCtx != null) return HeloTarget(HeloCtx, real);
            Unit u;
            if (Ctx == null || InPass || !Active || !_units.TryGetValue(Ctx, out u) || !u.OnPartner) return real;
            return Partner;
        }

        // AI helicopters (co-op): the game gives them "the player's" true position as a waypoint (SetPlayerPositionAsWaypoint), so
        // for a helicopter "the player" is the nearer of the two subs, kept for 60 s (no flip-flopping over a dip).
        public static Helicopter HeloCtx;
        static readonly Dictionary<Helicopter, KeyValuePair<Vessel, float>> _heloTarget = new Dictionary<Helicopter, KeyValuePair<Vessel, float>>();
        static Vessel HeloTarget(Helicopter h, Vessel real)
        {
            if (!Active || !CoopMatch.On || h == null || real == null) return real;
            KeyValuePair<Vessel, float> kv;
            if (_heloTarget.TryGetValue(h, out kv) && kv.Key != null && !kv.Key.isSinking && Time.time < kv.Value) return kv.Key;
            Vector3 p = h.transform.position;
            Vessel pick = real.isSinking ? Partner : Partner.isSinking ? real : (Vector3.Distance(p, Partner.transform.position) < Vector3.Distance(p, real.transform.position) ? Partner : real);
            if (!_heloTarget.ContainsKey(h) || _heloTarget[h].Key != pick) Log("AI helicopter goes for " + (pick == Partner ? "the partner" : "the player"));
            _heloTarget[h] = new KeyValuePair<Vessel, float>(pick, Time.time + 60f);
            return pick;
        }
        public static Helicopter EnterHelo(Helicopter h) { Helicopter prev = HeloCtx; HeloCtx = h; return prev; }
        public static void LeaveHelo(Helicopter prev) { HeloCtx = prev; }

        /// <summary>The vessel this AI unit acts on (the partner or the real player).</summary>
        public static Vessel TargetOf(VesselAI ai)
        {
            Vessel real = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
            Unit u;
            if (ai == null || !Active || !_units.TryGetValue(ai, out u) || !u.OnPartner) return real;
            return Partner;
        }

        public static VesselAI Enter(VesselAI ai) { VesselAI prev = Ctx; if (ai != null) Ctx = ai; return prev; }
        public static void Leave(VesselAI prev) { Ctx = prev; }

        // ---------- a hunter-killer team per player ----------
        // The game runs one team for the whole fleet: when a surface ship begins an attack (CombatAI.BeginAttackOnPosition) it
        // becomes the KILLER and every other surface ship goes back to DEFENDER, then the nearest DEFENDER with an active sonar
        // becomes its HUNTER. With two players that meant a unit starting on the partner called off the attack on the player
        // (and back). Here the reset only applies to units on the same target: a KILLER or HUNTER on the other player keeps its job.
        class RoleState { public VesselAI Ai; public string Role; public int Action; public Vector3 Pos, Lkp; }
        static List<RoleState> _roleSnap;
        static readonly Dictionary<VesselAI, float> _teamLogAt = new Dictionary<VesselAI, float>();
        public static int TeamKeeps;
        static readonly MethodInfo AssignNewHunterM = AccessTools.Method(typeof(CombatAI), "AssignNewHunter");

        public static void BeforeTeams(Vessel attacker)
        {
            _roleSnap = null;
            if (!CoopSettings.Teams || !CoopMatch.On || !Active || Duel.Session == null || !Duel.Session.IsHost || attacker == null || attacker.vesselai == null) return;
            if (!_units.ContainsKey(attacker.vesselai)) return;
            _roleSnap = new List<RoleState>();
            foreach (VesselAI ai in _units.Keys)
            {
                if (ai == null || ai == attacker.vesselai || ai.parentVessel == null || ai.parentVessel.isSinking || ai.sensordata == null) continue;
                if (ai.attackRole == "KILLER" || ai.attackRole == "HUNTER")
                    _roleSnap.Add(new RoleState { Ai = ai, Role = ai.attackRole, Action = ai.takingAction, Pos = ai.actionPosition, Lkp = ai.sensordata.lastKnownTargetPosition });
            }
        }

        public static void AfterTeams(CombatAI c, Vessel attacker, Vector3 pos)
        {
            List<RoleState> snap = _roleSnap; _roleSnap = null;
            if (snap == null || snap.Count == 0 || attacker == null || attacker.vesselai == null) return;
            Unit ua; if (!_units.TryGetValue(attacker.vesselai, out ua)) return;
            bool hunterTaken = false;
            foreach (RoleState r in snap)
            {
                Unit u; if (r.Ai == null || !_units.TryGetValue(r.Ai, out u)) continue;
                if (u.OnPartner == ua.OnPartner) continue; // same target: the game's rule, one team per target
                if (r.Ai.attackRole == r.Role && r.Ai.takingAction == r.Action) continue;
                if (c != null && c.hunterVessel != null && c.hunterVessel.vesselai == r.Ai) hunterTaken = true;
                r.Ai.attackRole = r.Role; r.Ai.takingAction = r.Action; r.Ai.actionPosition = r.Pos; r.Ai.sensordata.lastKnownTargetPosition = r.Lkp;
                TeamKeeps++;
                float at; if (!_teamLogAt.TryGetValue(r.Ai, out at) || Time.time - at > 60f)
                {
                    _teamLogAt[r.Ai] = Time.time;
                    Duel.Log("Co-op AI: " + Name(r.Ai) + " stays " + r.Role + " on the " + (u.OnPartner ? "partner" : "player") + " while " + Name(attacker.vesselai) + " attacks the " + (ua.OnPartner ? "partner" : "player") + " (a team per player)");
                }
            }
            if (hunterTaken && c != null && AssignNewHunterM != null)
            {
                // the game's new hunter was the other team's unit (reset to DEFENDER a moment ago): pick another
                c.hunterVessel = null;
                try { AssignNewHunterM.Invoke(c, new object[] { attacker, pos }); } catch (System.Exception ex) { Duel.Log("~Co-op AI: new hunter failed: " + ex.Message); }
                Duel.Log("Co-op AI: " + Name(attacker.vesselai) + "'s hunter is now " + (c.hunterVessel != null && c.hunterVessel.vesselai != null ? Name(c.hunterVessel.vesselai) : "none"));
            }
        }

        static void SetCachedTarget(VesselAI ai, Vessel v) { try { if (ai != null && v != null) PV.SetValue(ai, v); } catch (System.Exception) { } }

        static void ClearUnits()
        {
            Vessel real = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
            foreach (VesselAI ai in _units.Keys) if (ai != null) SetCachedTarget(ai, real);
            _units.Clear();
        }

        /// <summary>Transpiler helper: replace `playervesselsonlevel[0]` reads chosen by pick with Coop.Target().</summary>
        public static IEnumerable<CodeInstruction> Redirect(IEnumerable<CodeInstruction> code, string where, System.Func<List<CodeInstruction>, int, bool> pick)
        {
            FieldInfo pv = AccessTools.Field(typeof(GameDataManager), "playervesselsonlevel");
            MethodInfo tg = AccessTools.Method(typeof(Coop), "Target");
            List<CodeInstruction> l = new List<CodeInstruction>(code);
            int n = 0, all = 0;
            for (int i = 0; i + 2 < l.Count; i++)
            {
                if (l[i].opcode != System.Reflection.Emit.OpCodes.Ldsfld || !Equals(l[i].operand, pv) || l[i + 1].opcode != System.Reflection.Emit.OpCodes.Ldc_I4_0 || l[i + 2].opcode != System.Reflection.Emit.OpCodes.Ldelem_Ref) continue;
                all++;
                if (l[i + 1].labels.Count > 0 || l[i + 2].labels.Count > 0 || !pick(l, i)) continue;
                l[i].opcode = System.Reflection.Emit.OpCodes.Call; l[i].operand = tg;
                l[i + 1].opcode = System.Reflection.Emit.OpCodes.Nop; l[i + 1].operand = null;
                l[i + 2].opcode = System.Reflection.Emit.OpCodes.Nop; l[i + 2].operand = null;
                n++;
            }
            Duel.Log("Co-op: " + where + ": " + n + " of " + all + " player reads go to the unit's target");
            return l;
        }

        /// <summary>True if within the next `ahead` instructions after the read at i one matches.</summary>
        public static bool Ahead(List<CodeInstruction> l, int i, int ahead, System.Func<CodeInstruction, bool> f)
        {
            for (int k = i + 3; k < l.Count && k <= i + 2 + ahead; k++) if (f(l[k])) return true;
            return false;
        }

        public static VesselAI AiOf(Component c)
        {
            if (c == null) return null;
            Vessel v = c.GetComponentInParent<Vessel>();
            return v != null ? v.vesselai : null;
        }

        // ---------- log ----------
        // Attack runs: an AI unit sets attackingPlayer, pings once a second for 5 s ("range gating", read in VesselAI.FixedUpdate),
        // then fires (CommenceAttack). Raf heard pings every second (6 Dec): log each run with its target, to compare the rate
        // with plain single player (dev keys on).
        static readonly Dictionary<VesselAI, bool> _attacking = new Dictionary<VesselAI, bool>();
        static void WatchAttacks()
        {
            Vessel[] ev = GameDataManager.enemyvesselsonlevel;
            if (ev == null || GameDataManager.playervesselsonlevel == null || GameDataManager.playervesselsonlevel.Length == 0 || GameDataManager.playervesselsonlevel[0] == null) return;
            foreach (Vessel v in ev)
            {
                if (v == null || v.vesselai == null || !v.vesselai.enabled) continue;
                bool now = v.vesselai.attackingPlayer, was;
                _attacking.TryGetValue(v.vesselai, out was);
                if (now && !was)
                {
                    Unit u; bool onP = Active && _units.TryGetValue(v.vesselai, out u) && u.OnPartner;
                    Duel.Log("AI attack run: " + v.databaseshipdata.shipclass + " [" + v.vesselListIndex + "] on " + (onP ? "the partner" : "the player") + " (pings 1/s for 5 s, then fires), "
                        + Kyd(v.transform.position, (onP ? Partner : GameDataManager.playervesselsonlevel[0]).transform.position) + " kyd");
                }
                _attacking[v.vesselai] = now;
            }
        }

        public static int StandInTelegraph = 3;
        static float _lastDamage = -1f; static bool _sunkLogged;
        static float _logAt;
        static float _endCheckAt;
        static bool _exitShown; static float _decidedAt = -1f;
        static bool _wasActive;
        public static void Tick()
        {
            bool act = Active;
            if (_wasActive && !act && _units.Count > 0) { Log("partner gone (sunk or left): the AI hunts the player only"); ClearUnits(); }
            _wasActive = act;
            try { CoopSpectate.Tick(); } catch (System.Exception) { }
            try { CoopGuest.Tick(); } catch (System.Exception) { }
            try { CoopCommanders.Tick(); } catch (System.Exception ex) { Duel.Log("~Co-op commanders tick failed: " + ex.Message); }
            try { CoopSettings.Tick(); } catch (System.Exception ex) { Duel.Log("~Co-op wire guidance failed: " + ex.Message); }
            if (CoopMatch.On && Duel.ResultFinal && !_exitShown)
            {
                if (_decidedAt < 0f) _decidedAt = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - _decidedAt > 8f)
                {
                    _exitShown = true;
                    try { UIFunctions.globaluifunctions.missionmanager.BringInExitMenu(false); Log("match decided: exit menu shown (Leave Combat ends the mission)"); }
                    catch (System.Exception ex) { Log("exit menu: " + ex.Message); }
                }
            }
            if (CoopMatch.On && Time.realtimeSinceStartup >= _endCheckAt) { _endCheckAt = Time.realtimeSinceStartup + 3f; try { Duel.CoopCheckEnd(); } catch (System.Exception) { } }
            if (GameDataManager.missionMode && Duel.Session != null && CwmpPlugin.DevKeysOn) { try { WatchAttacks(); } catch (System.Exception) { } }
            if (Partner != null && !Duel.InDuel)
            {
                float dmg = Partner.damagesystem != null && Partner.damagesystem.shipTotalDamagePoints > 0f ? Partner.damagesystem.shipCurrentDamagePoints / Partner.damagesystem.shipTotalDamagePoints * 100f : 0f;
                if (_lastDamage >= 0f && dmg > _lastDamage + 0.05f) Log("partner hit: damage " + _lastDamage.ToString("F0") + "% -> " + dmg.ToString("F0") + "%");
                _lastDamage = dmg;
                if (Partner.isSinking && !_sunkLogged) { _sunkLogged = true; Log("partner is sinking (damage " + dmg.ToString("F0") + "%)"); }
            }
            if (!Active || Time.realtimeSinceStartup < _logAt) return;
            _logAt = Time.realtimeSinceStartup + 15f;
            string s = "";
            foreach (KeyValuePair<VesselAI, Unit> kv in _units)
            {
                VesselAI ai = kv.Key; if (ai == null) continue;
                s += (s.Length > 0 ? "; " : "") + Name(ai) + " " + Kyd(ai.transform.position, Partner.transform.position) + " kyd from partner, " + Kyd(ai.transform.position, GameDataManager.playervesselsonlevel[0].transform.position) + " from you, tracks: you " + (Heard(kv.Value.Player) ? Db(kv.Value.Player).ToString("F0") : "-") + " partner " + (Heard(kv.Value.Partner) ? Db(kv.Value.Partner).ToString("F0") : "-") + ", acts on " + (kv.Value.OnPartner ? "partner" : "you")
                    + (ai.sensordata.playerDetected ? " held " + ai.sensordata.decibelsTotalDetected.ToString("F0") : " none") + ", action " + ai.takingAction + (ai.attackingPlayer ? " attacking" : "") + " " + ai.attackRole
                    + ", " + Motion(ai)
                    + ", signal you " + kv.Value.RawPlayer.ToString("F1") + " partner " + kv.Value.RawPartner.ToString("F1") + ", gear " + Equip(kv.Value.Player) + "/" + Equip(kv.Value.Partner);
            }
            float nz = 0f; try { if (_sm != null) nz = (float)AccessTools.Method(typeof(SensorManager), "GetVesselNoiseLevel").Invoke(_sm, new object[] { Partner }); } catch (System.Exception) { }
            Log("AI: " + CoopCommanders.Summary() + "; team keeps " + TeamKeeps);
            Log("partner noise " + nz.ToString("F0") + " dB, speed " + (Partner.vesselmovement != null ? (Partner.vesselmovement.shipSpeed.z * 10f).ToString("F1") : "?") + " (shipSpeed.z x10), " + (Partner.damagesystem != null ? "damage " + (Partner.damagesystem.shipCurrentDamagePoints / Partner.damagesystem.shipTotalDamagePoints * 100f).ToString("F0") + "%" : "") + " | " + s);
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

    // ---------- which AI unit is running (context for Coop.Target) ----------
    [HarmonyPatch(typeof(VesselAI), "FixedUpdate")]
    static class Patch_Coop_CtxVesselAI
    {
        static void Prefix(VesselAI __instance, out VesselAI __state) { __state = Coop.Enter(__instance); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }

        // Only the read that stores the target's position as the unit's last known target position; the two range checks
        // for the ping line and the "range gating" icon are the real player's.
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            return Coop.Redirect(code, "VesselAI.FixedUpdate", (l, i) => Coop.Ahead(l, i, 6, c => c.opcode == System.Reflection.Emit.OpCodes.Stfld && c.operand is FieldInfo && ((FieldInfo)c.operand).Name == "lastKnownTargetPosition"));
        }
    }

    [HarmonyPatch(typeof(Enemy_Torpedo), "FixedUpdate")]
    static class Patch_Coop_CtxEnemyTorpedo
    {
        static void Prefix(Enemy_Torpedo __instance, out VesselAI __state) { __state = Coop.Enter(Coop.AiOf(__instance)); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }
    }

    [HarmonyPatch(typeof(CombatAI), "CheckToAttackPlayer")]
    static class Patch_Coop_CtxCheckToAttack
    {
        static void Prefix(Vessel activeVessel, out VesselAI __state) { __state = Coop.Enter(activeVessel != null ? activeVessel.vesselai : null); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }
    }

    [HarmonyPatch(typeof(CombatAI), "BeginAttackOnPosition")]
    static class Patch_Coop_CtxBeginAttack
    {
        static void Prefix(Vessel attackingVessel, out VesselAI __state) { __state = Coop.Enter(attackingVessel != null ? attackingVessel.vesselai : null); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }
    }

    [HarmonyPatch(typeof(CombatAI), "BeginAttackOnPosition")]
    static class Patch_Coop_Teams
    {
        static void Prefix(Vessel attackingVessel) { try { Coop.BeforeTeams(attackingVessel); } catch (System.Exception) { } }
        static void Postfix(CombatAI __instance, Vessel attackingVessel, Vector3 positionToAttack) { try { Coop.AfterTeams(__instance, attackingVessel, positionToAttack); } catch (System.Exception ex) { Duel.Log("~Co-op teams failed: " + ex.Message); } }
    }

    [HarmonyPatch(typeof(CombatAI), "Retreat")]
    static class Patch_Coop_CtxRetreat
    {
        static void Prefix(Vessel activeVessel, out VesselAI __state) { __state = Coop.Enter(activeVessel != null ? activeVessel.vesselai : null); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }
    }

    [HarmonyPatch(typeof(CombatAI), "CheckClearLOSToTarget")]
    static class Patch_Coop_CtxLos
    {
        static void Prefix(Vessel firingVessel, out VesselAI __state) { __state = Coop.Enter(firingVessel != null ? firingVessel.vesselai : null); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }
    }

    [HarmonyPatch(typeof(CombatAI), "GetActualPositionToAttack")]
    static class Patch_Coop_CtxActualPos
    {
        static void Prefix(Transform attackingTransform, out VesselAI __state) { __state = Coop.Enter(Coop.AiOf(attackingTransform)); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }
    }

    [HarmonyPatch(typeof(CombatAI), "AttackPosition")]
    static class Patch_Coop_CtxAttackPosition
    {
        static void Prefix(int i, out VesselAI __state)
        {
            Vessel[] e = GameDataManager.enemyvesselsonlevel;
            __state = Coop.Enter(e != null && i >= 0 && i < e.Length && e[i] != null ? e[i].vesselai : null);
        }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }
    }

    // ---------- the AI's decision code: every player read is the unit's target ----------
    [HarmonyPatch]
    static class Patch_Coop_TargetReads
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(VesselAI), "CommenceAttack");
            yield return AccessTools.Method(typeof(VesselAI), "ActionCheck");
            yield return AccessTools.Method(typeof(VesselAI), "GetTorpedoToAttack");
            yield return AccessTools.Method(typeof(VesselAI), "GetAttackType");
            yield return AccessTools.Method(typeof(CombatAI), "GetActualPositionToAttack");
            yield return AccessTools.Method(typeof(CombatAI), "BeginAttackOnPosition");
            yield return AccessTools.Method(typeof(CombatAI), "PlayerIsCombatWorthy");
            yield return AccessTools.Method(typeof(CombatAI), "Retreat");
            yield return AccessTools.Method(typeof(CombatAI), "CheckClearLOSToTarget");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            return Coop.Redirect(code, original.DeclaringType.Name + "." + original.Name, (l, i) => true);
        }
    }

    /// <summary>FireTorpedo: only the lead (the target's speed); the launch transient and its message are the real player's.</summary>
    [HarmonyPatch(typeof(Enemy_Torpedo), "FireTorpedo")]
    static class Patch_Coop_FireTorpedoReads
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            return Coop.Redirect(code, "Enemy_Torpedo.FireTorpedo", (l, i) => l[i + 3].opcode == System.Reflection.Emit.OpCodes.Ldfld && l[i + 3].operand is FieldInfo && ((FieldInfo)l[i + 3].operand).Name == "vesselmovement");
        }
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
                Vessel me = Coop.Target();
                Duel.Log("Co-op test: " + (ai != null && ai.parentVessel != null ? ai.parentVessel.databaseshipdata.shipclass : "?") + " fired a torpedo at "
                    + (me == Coop.Partner ? "the partner" : "the player") + ", partner at " + (ai != null ? (Vector3.Distance(ai.transform.position, Coop.Partner.transform.position) * GameDataManager.yardsScale / 1000f).ToString("F1") : "?") + " kyd");
            }
            catch (System.Exception) { }
        }
    }
}

namespace ColdWatersMP
{
    /// <summary>Co-op over the network, step 1 (docs/COOP.md "The 2-player game"): the host picks the engagement "Co-op vs
    /// AI" and starts a single mission; the mission's own enemy list (as the game rolled it for the host) travels with the
    /// match, and both games build the same enemy list: the other player's puppet block first (as in a duel), then the
    /// mission's AI ships ("hostiles"), then neutral traffic. The host runs the hostiles' AI (they hunt both players through
    /// Coop.Target); the client shows them as copies, through the neutral-traffic machinery (Ambient), widened from
    /// neutrals to every host-run vessel. Step 1 has no AI weapons on the client (its puppet can't be hit in the host's
    /// game), no aircraft and no co-op result.</summary>
    public static class CoopMatch
    {
        public static bool On;                       // the current mission is a co-op match (both games)
        public static int HostEnemyMore, HostAggression; public static bool HostWire, HostShared; // the host's co-op settings (client window)
        public static bool HostIsCoop { get { return Count > 0; } }
        static int[] _cls; static string[] _beh; static bool[] _crit; static int[] _inst, _slots;
        public static int Count { get { return _cls == null ? 0 : _cls.Length; } }

        /// <summary>Host, before the duel rewrite: the mission's enemy list as the game rolled it.</summary>
        public static void HostCapture(LevelLoadData d)
        {
            _cls = null; _beh = null; _crit = null; _inst = null; _slots = null;
            if (Duel.Engagement != Duel.CoopMode || d == null || d.kmShipClasses == null) return;
            int n0 = System.Math.Min(d.kmShipClasses.Length, 12);
            if (n0 == 0) { _cls = null; Duel.Log("Co-op: the mission has no enemies"); return; }
            // More enemies: copies of the mission's combat vessels (not its whales), in order.
            List<int> pool = new List<int>();
            for (int i = 0; i < n0; i++) if (!IsBiologic(d.kmShipClasses[i])) pool.Add(i);
            int n = n0 + (pool.Count == 0 ? 0 : System.Math.Min(CoopSettings.Extra(pool.Count, 12), 12 - n0));
            _cls = new int[n]; _beh = new string[n]; _crit = new bool[n]; _inst = new int[n]; _slots = new int[n];
            for (int k = 0; k < n; k++)
            {
                int i = k < n0 ? k : pool[(k - n0) % pool.Count];
                _cls[k] = d.kmShipClasses[i];
                _beh[k] = d.enemyShipBehaviour != null && i < d.enemyShipBehaviour.Length && d.enemyShipBehaviour[i] != null ? d.enemyShipBehaviour[i] : "DEFENSIVE";
                _crit[k] = d.enemyUnitMissionCritical != null && i < d.enemyUnitMissionCritical.Length && d.enemyUnitMissionCritical[i];
                _inst[k] = d.kmShipInstances != null && i < d.kmShipInstances.Length ? d.kmShipInstances[i] : 0;
                _slots[k] = d.kmSlots != null && i < d.kmSlots.Length ? d.kmSlots[i] : 0;
            }
            Duel.Log("Co-op: the mission's enemies for this match: " + n + (n > n0 ? " (" + n0 + " in the mission, " + CoopSettings.EnemyMoreNames[CoopSettings.EnemyMore] + ")" : "") + ": " + Describe());
        }

        static bool IsBiologic(int shipId)
        {
            try { foreach (DatabaseShipData x in UIFunctions.globaluifunctions.database.databaseshipdata) if (x != null && x.shipID == shipId) return x.shipType == "BIOLOGIC"; }
            catch (System.Exception) { }
            return false;
        }

        public static string Describe()
        {
            string s = "";
            try
            {
                DatabaseShipData[] db = UIFunctions.globaluifunctions.database.databaseshipdata;
                for (int i = 0; i < Count; i++)
                {
                    string c = _cls[i].ToString();
                    foreach (DatabaseShipData x in db) if (x != null && x.shipID == _cls[i]) { c = x.shipclass; break; }
                    s += (s.Length > 0 ? ", " : "") + c;
                }
            }
            catch (System.Exception) { }
            return s;
        }

        /// <summary>In the match message (appended at the end: older clients stop reading before it).</summary>
        public static void Write(BinaryWriter w)
        {
            w.Write(Count);
            for (int i = 0; i < Count; i++) { w.Write(_cls[i]); w.Write(_beh[i]); w.Write(_crit[i]); w.Write(_inst[i]); w.Write(_slots[i]); }
            w.Write((byte)CoopSettings.EnemyMore); w.Write((byte)CoopSettings.Aggression); w.Write(CoopSettings.WireGuide); w.Write(CoopContacts.Shared);
            CoopGuest.Write(w);
        }

        public static void Read(BinaryReader r, bool keep)
        {
            if (r.BaseStream.Position >= r.BaseStream.Length) { if (keep) _cls = null; return; }
            int n = r.ReadInt32();
            if (n < 0 || n > 12) throw new IOException("bad co-op list");
            int[] cls = new int[n]; string[] beh = new string[n]; bool[] crit = new bool[n]; int[] inst = new int[n], slots = new int[n];
            for (int i = 0; i < n; i++) { cls[i] = r.ReadInt32(); beh[i] = r.ReadString(); crit[i] = r.ReadBoolean(); inst[i] = r.ReadInt32(); slots[i] = r.ReadInt32(); }
            if (r.BaseStream.Position + 4 <= r.BaseStream.Length) { HostEnemyMore = r.ReadByte(); HostAggression = r.ReadByte(); HostWire = r.ReadBoolean(); HostShared = r.ReadBoolean(); }
            if (keep) CoopGuest.Read(r);
            if (!keep) return;
            if (n == 0) { _cls = null; return; }
            _cls = cls; _beh = beh; _crit = crit; _inst = inst; _slots = slots;
            Duel.Log("Co-op: the host's mission enemies: " + n + " (" + Describe() + ")");
        }

        /// <summary>Both games, in the duel rewrite: the mission's enemies from index `at` (arrays already sized).</summary>
        public static void Fill(LevelLoadData d, int at)
        {
            for (int i = 0; i < Count; i++)
            {
                d.kmShipClasses[at + i] = _cls[i]; d.enemyShipBehaviour[at + i] = _beh[i];
                d.enemyUnitMissionCritical[at + i] = _crit[i]; d.kmShipInstances[at + i] = _inst[i]; d.kmSlots[at + i] = _slots[i];
            }
        }

        static string _status = ""; static float _statusAt;
        /// <summary>Compact overlay in a co-op match: the partner (class, range, bearing, damage) and the enemies afloat.</summary>
        public static string StatusLine()
        {
            if (!On || !Duel.InDuel) return "";
            if (Time.realtimeSinceStartup < _statusAt) return _status;
            _statusAt = Time.realtimeSinceStartup + 1f;
            try
            {
                string s = "";
                Vessel me = GameDataManager.playervesselsonlevel[0];
                Opponent o = Duel.InGame.Count > 0 ? Duel.InGame[0] : null;
                if (o != null && o.Puppet != null && me != null)
                {
                    Vector3 d = o.Puppet.transform.position - me.transform.position;
                    float brg = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);
                    float kyd = new Vector2(d.x, d.z).magnitude * GameDataManager.yardsScale / 1000f;
                    DamageSystem ds = o.Puppet.damagesystem;
                    float dmg = ds != null && ds.shipTotalDamagePoints > 0f ? ds.shipCurrentDamagePoints / ds.shipTotalDamagePoints * 100f : 0f;
                    s = "Partner " + o.Puppet.databaseshipdata.shipclass + (o.Sunk ? " LOST" : " bearing " + brg.ToString("000") + ", " + kyd.ToString("F1") + " kyd, damage " + dmg.ToString("F0") + "%");
                }
                int afloat = 0, all = 0;
                Vessel[] ev = GameDataManager.enemyvesselsonlevel;
                if (ev != null) for (int i = Duel.HostileStart; i < Duel.HostileStart + Duel.HostileCount && i < ev.Length; i++) if (ev[i] != null && Duel.IsCombatant(ev[i])) { all++; if (!ev[i].isSinking) afloat++; }
                s += (s.Length > 0 ? " | " : "") + "Enemies afloat " + afloat + "/" + all;
                _status = s;
            }
            catch (System.Exception) { _status = ""; }
            return _status;
        }

        /// <summary>Host, after the load: the hostiles hunt the other player too.</summary>
        public static void AfterLoad()
        {
            if (!On) return;
            if (Duel.Session != null && !Duel.Session.IsHost) CoopContacts.Shared = HostShared; // the host decides
            Coop.Reset();
            if (Duel.Session != null && Duel.Session.IsHost && Duel.InGame.Count > 0 && Duel.InGame[0].Puppet != null)
            {
                Coop.Partner = Duel.InGame[0].Puppet;
                Duel.Log("Co-op: hostiles " + Duel.HostileStart + ".." + (Duel.HostileStart + Duel.HostileCount - 1) + " run here and hunt both of us; partner = " + Duel.InGame[0].Label + "'s " + Coop.Partner.databaseshipdata.shipclass);
            }
            else Duel.Log("Co-op: hostiles " + Duel.HostileStart + ".." + (Duel.HostileStart + Duel.HostileCount - 1) + " are run by the host");
        }
    }
}

namespace ColdWatersMP
{
    /// <summary>Co-op difficulty (host settings, Battle tab, Raf 6 Dec: "more opponents, more intelligent AI"). Only the host
    /// runs the AI, so nothing here is sent except the enemy list, which travels with the match anyway.</summary>
    public static class CoopSettings
    {
        public static int EnemyMore;   // 0 as the mission, 1 half as many again, 2 twice as many
        public static int Aggression;  // 0 as the difficulty, 1 aggressive, 2 relentless
        public static bool WireGuide = true;
        public static readonly string[] EnemyMoreNames = { "As the mission", "Half as many again", "Twice as many" };
        public static readonly string[] AggressionNames = { "As the difficulty", "Aggressive", "Relentless" };
        // Host-only (placement and AI run on the host's game).
        public static int StartRange;  // 0 as the mission; 1..3: the host starts this far from the enemy's centre
        public static readonly float[] StartRangeNm = { 0f, 5f, 10f, 20f };
        public static readonly string[] StartRangeNames = { "As the mission", "Close (5 nm)", "Medium (10 nm)", "Long (20 nm)" };
        public static int Spacing;     // 0 together (1 nm), 1 apart (4 nm)
        public static readonly float[] SpacingNm = { 1f, 4f };
        public static readonly string[] SpacingNames = { "Together (1 nm)", "Apart (4 nm)" };
        public static bool Teams = true; // a hunter-killer team per player (the game has one for the whole fleet)
        public static bool Escorts = true; // escorts face the attack instead of turning their stern to it (CoopCommanders.Escort)

        /// <summary>CombatAI.InitialiseCombatAI postfix (host, co-op): bigger salvos and more weapons in the water.
        /// The game's own values (read): torpedo salvo 2/3/3/4, weapons in play 6/9/12/.. by difficulty.</summary>
        public static void AfterInitCombatAI(CombatAI c)
        {
            if (!CoopMatch.On || Duel.Session == null || !Duel.Session.IsHost || c == null) return;
            float salvo0 = c.torpedoSalvoSize; int max0 = c.maxWeaponsInPlay;
            if (Aggression > 0)
            {
                c.torpedoSalvoSize += Aggression;
                c.missileSalvoSize += Aggression;
                c.maxWeaponsInPlay = Mathf.RoundToInt(max0 * (1f + 0.5f * Aggression));
            }
            Duel.Log("Co-op AI: " + AggressionNames[Aggression] + ": torpedo salvo " + salvo0 + " -> " + c.torpedoSalvoSize + ", weapons in play " + max0 + " -> " + c.maxWeaponsInPlay + "; wire guidance " + (WireGuide ? "on" : "off") + "; enemy teams " + (Teams ? "one per player" : "one") + "; escorts " + (Escorts ? "face the threat" : "turn away") + "; commanders " + CoopCommanders.ModeNames[CoopCommanders.Mode] + "; start " + StartRangeNames[StartRange] + ", " + SpacingNames[Spacing]);
        }

        // ---------- wire guidance ----------
        static float _wireAt;
        static readonly HashSet<Torpedo> _guided = new HashSet<Torpedo>();
        static readonly HashSet<Torpedo> _seen = new HashSet<Torpedo>();
        static readonly Dictionary<Torpedo, float> _born = new Dictionary<Torpedo, float>();
        public static int WireUpdates;

        /// <summary>Host, co-op, every second: an AI torpedo still on its wire and not yet locked on is steered to where its
        /// launcher now places its target (the launcher's track), as a player does with the wire. The game's AI never
        /// steers after launch (Torpedo.FixedUpdate turns towards initialWaypointPosition until it starts searching).</summary>
        public static void Tick()
        {
            if (!WireGuide || !CoopMatch.On || Duel.Session == null || !Duel.Session.IsHost) return;
            if (Time.time < _wireAt) return;
            _wireAt = Time.time + 1f;
            foreach (Torpedo t in Object.FindObjectsOfType<Torpedo>())
            {
                if (t != null && t.vesselFiredFrom != null && Duel.IsHostile(t.vesselFiredFrom) && _seen.Add(t))
                    Duel.Log("~Co-op AI torpedo from " + t.vesselFiredFrom.databaseshipdata.shipclass + ": wire-guided " + (t.databaseweapondata != null && t.databaseweapondata.wireGuided) + ", on wire " + t.onWire + ", searching " + t.searching + ", locked " + (t.targetTransform != null) + ", launcher holds a track " + (t.vesselFiredFrom.vesselai != null && t.vesselFiredFrom.vesselai.sensordata != null && t.vesselFiredFrom.vesselai.sensordata.playerDetected));
                // The AI launches wire-guided weapons without a wire (onWire false, seen 6 Dec: Krivak UGMT-1); we model a crew that
                // keeps it: a wire-guided weapon, launcher afloat, at most 10 min after launch.
                if (t == null || t.databaseweapondata == null || !t.databaseweapondata.wireGuided || t.searching || t.targetTransform != null || t.destroyMe) continue;
                float born; if (!_born.TryGetValue(t, out born)) { born = Time.time; _born[t] = born; }
                if (Time.time - born > 600f) continue;
                Vessel from = t.vesselFiredFrom;
                if (from == null || from.isSinking || !Duel.IsHostile(from) || from.vesselai == null || from.vesselai.sensordata == null) continue;
                SensorData sd = from.vesselai.sensordata;
                if (!sd.playerDetected) continue; // nothing better to steer by
                Vector3 to = sd.lastKnownTargetPosition;
                if (!NanGuard.Ok(to) || to == Vector3.zero) continue;
                float ang; if (_spread.TryGetValue(t, out ang)) to = Fan(from.transform.position, to, ang); // keep its place in the fan
                float moved = Vector3.Distance(t.initialWaypointPosition, to) * GameDataManager.yardsScale;
                if (moved < 100f) continue;
                t.initialWaypointPosition = to;
                WireUpdates++;
                if (_guided.Add(t)) Duel.Log("Co-op AI: " + from.databaseshipdata.shipclass + " steers its torpedo on the wire (waypoint moved " + moved.ToString("F0") + " yd)");
            }
        }

        public static void Reset() { _guided.Clear(); _seen.Clear(); _born.Clear(); WireUpdates = 0; _spread.Clear(); _lastShot.Clear(); _salvoIdx.Clear(); Spreads = 0; }

        // ---------- salvo spread ----------
        // The game aims every torpedo of a salvo at the same lead point (Enemy_Torpedo.FireTorpedo, read 6 Dec: one waypoint
        // from the target's position, heading and speed, 80% of the way; no fan). With Aggressive/Relentless the host fans
        // a launcher's follow-on shots at the same target (within 45 s): 0, +a, -a, +2a, -2a ... about 600 yd apart at the
        // waypoint (3-12 deg), so a target that turns away still meets one.
        static readonly Dictionary<Torpedo, float> _spread = new Dictionary<Torpedo, float>();
        static readonly Dictionary<Vessel, float> _lastShot = new Dictionary<Vessel, float>();
        static readonly Dictionary<Vessel, int> _salvoIdx = new Dictionary<Vessel, int>();
        internal static bool InFire, FireSnap; internal static Torpedo Fired;
        public static int Spreads;

        internal static Vector3 Fan(Vector3 from, Vector3 to, float deg)
        {
            Vector3 d = to - from; float y = to.y; d.y = 0f;
            Vector3 r = from + Quaternion.Euler(0f, deg, 0f) * d; r.y = y; return r;
        }

        internal static void AfterFire()
        {
            Torpedo t = Fired; Fired = null;
            if (Aggression == 0 || !CoopMatch.On || Duel.Session == null || !Duel.Session.IsHost) return;
            if (FireSnap || t == null) { Duel.Log("~Co-op AI spread: shot not fanned (" + (FireSnap ? "snap shot" : "no torpedo caught") + ")"); return; }
            Vessel from = t.vesselFiredFrom;
            if (from == null || !Duel.IsHostile(from)) return;
            float last; int k = 0;
            if (_lastShot.TryGetValue(from, out last) && Time.time - last < 45f) k = _salvoIdx[from] + 1;
            _lastShot[from] = Time.time; _salvoIdx[from] = k;
            if (k == 0) return;
            Vector3 d = t.initialWaypointPosition - from.transform.position; d.y = 0f;
            float yd = d.magnitude * GameDataManager.yardsScale;
            if (yd < 500f || !NanGuard.Ok(t.initialWaypointPosition)) { Duel.Log("~Co-op AI spread: shot " + (k + 1) + " not fanned (lead point " + yd.ToString("F0") + " yd)"); return; }
            float a = Mathf.Clamp(Mathf.Atan2(600f, yd) * Mathf.Rad2Deg, 3f, 12f);
            int step = ((k - 1) % 4) / 2 + 1;               // 1,1,2,2,1,1,...
            float ang = (k % 2 == 1 ? 1f : -1f) * step * a;
            t.initialWaypointPosition = Fan(from.transform.position, t.initialWaypointPosition, ang);
            _spread[t] = ang; Spreads++;
            Duel.Log("Co-op AI: " + from.databaseshipdata.shipclass + " fans shot " + (k + 1) + " of its salvo " + ang.ToString("+0.0;-0.0") + " deg (" + (yd * Mathf.Abs(Mathf.Sin(ang * Mathf.Deg2Rad))).ToString("F0") + " yd off the lead point at " + yd.ToString("F0") + " yd)");
        }

        /// <summary>The mission's enemy list grown by the host's setting (copies of its own entries), at most `cap` in all.</summary>
        public static int Extra(int n, int cap) { int e = EnemyMore == 1 ? (n + 1) / 2 : EnemyMore == 2 ? n : 0; return System.Math.Max(0, System.Math.Min(e, cap - n)); }
    }

    [HarmonyPatch(typeof(CombatAI), "InitialiseCombatAI")]
    static class Patch_Coop_InitCombatAI
    {
        static void Postfix(CombatAI __instance) { try { CoopSettings.AfterInitCombatAI(__instance); } catch (System.Exception ex) { Duel.Log("~Co-op AI settings failed: " + ex.Message); } }
    }

    [HarmonyPatch(typeof(Enemy_Torpedo), "FireTorpedo")]
    static class Patch_Coop_Spread
    {
        static void Prefix(Enemy_Torpedo __instance) { CoopSettings.InFire = true; CoopSettings.Fired = null; CoopSettings.FireSnap = __instance.snapshot; }
        static void Postfix() { CoopSettings.InFire = false; try { CoopSettings.AfterFire(); } catch (System.Exception ex) { Duel.Log("~Co-op spread failed: " + ex.Message); } }
        static System.Exception Finalizer(System.Exception __exception) { CoopSettings.InFire = false; return __exception; }
    }

    /// <summary>The map decides an enemy torpedo's icon by our sonar each check (TacticalMap.RecordTorpedoPositions,
    /// read: CheckSingleSonar from our sub). Our partner's torpedoes travel on the team's data link: always shown.</summary>
    [HarmonyPatch(typeof(TacticalMap), "RecordTorpedoPositions")]
    static class Patch_Coop_PartnerTorpedoIcons
    {
        static void Postfix(TacticalMap __instance)
        {
            if (!CoopMatch.On) return;
            try
            {
                Torpedo[] all = __instance.sensormanager != null ? __instance.sensormanager.torpedoObjects : null;
                if (all == null) return;
                foreach (Torpedo t in all)
                    if (t != null && !t.isAirborne && t.tacMapTorpedoIcon != null && Weapons.IsFriendlyCopy(t) && !t.tacMapTorpedoIcon.gameObject.activeSelf)
                        t.tacMapTorpedoIcon.gameObject.SetActive(true);
            }
            catch (System.Exception) { }
        }
    }

    [HarmonyPatch(typeof(Torpedo), "InitialiseTorpedo")]
    static class Patch_Coop_SpreadCatch
    {
        static void Postfix(Torpedo __instance) { if (CoopSettings.InFire) CoopSettings.Fired = __instance; }
    }
}

namespace ColdWatersMP
{
    /// <summary>Co-op interface: the partner is always on your map, identified, with a full solution (both games know where
    /// the other player is; a team-mate you only hear by sonar was confusing in the network tests, 6 Dec). Their contact
    /// is never "lost" by your sonar sweep.</summary>
    public static class CoopMap
    {
        static bool _logged;
        public static int PartnerIndex()
        {
            if (!CoopMatch.On || Duel.InGame.Count == 0 || Duel.InGame[0].Puppet == null || Duel.InGame[0].Sunk) return -1;
            return Duel.InGame[0].Puppet.vesselListIndex;
        }

        public static void AfterSonarCheck(SensorManager sm)
        {
            int i = PartnerIndex();
            if (i < 0 || sm == null || sm.detectedByPlayer == null || i >= sm.detectedByPlayer.Length) return;
            if (!sm.detectedByPlayer[i]) sm.ContactDetected(i, "SONAR");
            if (sm.identifiedByPlayer != null && i < sm.identifiedByPlayer.Length && !sm.identifiedByPlayer[i]) sm.ContactIdentified(i);
            if (sm.solutionQualityOfContacts != null && i < sm.solutionQualityOfContacts.Length) sm.solutionQualityOfContacts[i] = 100f;
            // The icon only moves when the game's own TMA runs for it, i.e. when our sonar updates the contact: run it ourselves
            // (the icon stayed where the partner was first heard; seen 6 Dec after a teleport).
            Tma(sm, i);
            if (!_logged) { _logged = true; Duel.Log("Co-op: partner shown on our map (contact " + i + ")"); }
        }

        static readonly MethodInfo TmaM = AccessTools.Method(typeof(SensorManager), "CalculatePlayerTMA");
        public static void Tma(SensorManager sm, int i) { try { if (TmaM != null) TmaM.Invoke(sm, new object[] { i, true }); } catch (System.Exception) { } }

        public static void Reset() { _logged = false; }
    }

    [HarmonyPatch(typeof(SensorManager), "SonarCheck")]
    static class Patch_SonarCheck_CoopMap
    {
        [HarmonyPriority(Priority.Last - 1)]
        static void Postfix(SensorManager __instance) { if (Coop.InPass) return; try { CoopMap.AfterSonarCheck(__instance); CoopContacts.AfterSonarCheck(__instance); } catch (System.Exception ex) { Duel.Log("~Co-op map failed: " + ex.Message); } }
    }

    [HarmonyPatch(typeof(SensorManager), "CheckIfContactLost")]
    static class Patch_CheckIfContactLost_CoopPartner
    {
        static bool Prefix(int i) { return i < 0 || (i != CoopMap.PartnerIndex() && !CoopContacts.PartnerHolds(i)); }
    }
}

namespace ColdWatersMP
{
    /// <summary>Co-op spectating (Raf 28 Nov: a lost player follows the partner until the match ends). The game's camera
    /// orbits ManualCameraZoom.target (static). Once our own vessel has been sinking for 10 s, the camera goes to the
    /// partner's sub; whatever the game points it at afterwards (the wreck, an event camera), it goes back to the partner:
    /// after a real torpedo hit the target was not our own transform, and a check for that kept the camera on the wreck (6 Dec).</summary>
    public static class CoopSpectate
    {
        static float _sinkingSince = -1f; static bool _on;
        public static void Tick()
        {
            if (!CoopMatch.On) { _sinkingSince = -1f; _on = false; return; }
            Vessel me = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
            if (me == null || !me.isSinking) { _sinkingSince = -1f; return; }
            if (_sinkingSince < 0f) _sinkingSince = Time.time;
            if (Time.time - _sinkingSince < 10f) return;
            Opponent o = Duel.InGame.Count > 0 ? Duel.InGame[0] : null;
            if (o == null || o.Puppet == null || o.Sunk) return;
            Transform want = o.Puppet.transform;
            if (ManualCameraZoom.target == want) return;
            ManualCameraZoom.target = want;
            if (!_on) { _on = true; Duel.SayPublic("Spectating our partner's " + o.Puppet.databaseshipdata.shipclass); }
        }
    }
}

namespace ColdWatersMP
{
    /// <summary>AI surface weapons in co-op (6 Dec): guns, RBU mortars and missiles aim at the unit's chosen target. Every
    /// "player" read in these methods is an aiming decision (bearing, range, lead, target depth, the missile's target),
    /// read in the game's code; they all go to Coop.Target(). The unit's context is set around each method. A round's
    /// fuse depth is set from "the player's" depth in Projectile_DepthCharge.Start, which runs inside FireRBUMortar.</summary>
    [HarmonyPatch]
    static class Patch_Coop_SurfaceWeapons
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Enemy_RBU), "FireRBUMortar");
            yield return AccessTools.Method(typeof(Enemy_RBU), "FixedUpdate");
            yield return AccessTools.Method(typeof(Enemy_Guns), "FixedUpdate");
            yield return AccessTools.Method(typeof(Enemy_Guns), "GetGunsToFire");
            yield return AccessTools.Method(typeof(Enemy_Guns), "GunCycle");
            yield return AccessTools.Method(typeof(Enemy_Guns), "FireGun");
            yield return AccessTools.Method(typeof(Enemy_Missile), "FireMissile");
            yield return AccessTools.Method(typeof(Enemy_Missile), "LaunchMissile");
            yield return AccessTools.Method(typeof(Enemy_Missile), "FixedUpdate");
            yield return AccessTools.Method(typeof(Enemy_Missile), "GetSnapShotTargetPosition");
            yield return AccessTools.Method(typeof(Enemy_Missile), "LauncherCycle");
        }

        static void Prefix(Component __instance, out VesselAI __state) { __state = Coop.Enter(Coop.AiOf(__instance)); }
        static System.Exception Finalizer(System.Exception __exception, VesselAI __state) { Coop.Leave(__state); return __exception; }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            // FireMissile's first read only fetches the player's uifunctions: harmless either way. FireRBUMortar's only read decides
            // whether the real player's event camera shows the launch: feedback, so it stays the player (the context prefix
            // is still needed there: the round's fuse is set in Projectile_DepthCharge.Start, called inside it).
            bool rbu = original.Name == "FireRBUMortar";
            return Coop.Redirect(code, original.DeclaringType.Name + "." + original.Name, (l, i) => !rbu);
        }
    }

    [HarmonyPatch(typeof(Projectile_DepthCharge), "Start")]
    static class Patch_Coop_RoundFuse
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            return Coop.Redirect(code, "Projectile_DepthCharge.Start", (l, i) => true); // outside an AI unit's code Target() is the player
        }
    }

    [HarmonyPatch(typeof(Enemy_RBU), "FireRBUMortar")]
    static class Patch_Coop_AiRbuSend
    {
        static void Prefix(Enemy_RBU __instance) { Rounds.BeginAiFire(__instance); }
        static void Postfix() { Rounds.EndOwnFire(); }
    }

    [HarmonyPatch(typeof(Enemy_Guns), "FireGun")]
    static class Patch_Coop_AiGunSend
    {
        static void Prefix(Enemy_Guns __instance) { Rounds.BeginAiFire(__instance); }
        static void Postfix() { Rounds.EndOwnFire(); }
    }
}

namespace ColdWatersMP
{
    /// <summary>Co-op shared contacts ("arcade picture", Raf 28 Nov: shared/separate; shared for co-op). After each sonar
    /// check every game sends the mission enemies its own sonar holds (enemy index, solution, identified); the indexes are
    /// the same in both games (same enemy list). An enemy the partner holds shows on our map too, with at least their
    /// solution, and our sweep does not drop it while their reports are fresh (20 s). Each game runs its own sonar; the
    /// Sierra numbers are each game's own. Our own hold = our last passive signal above the game's detection threshold
    /// (SensorManager.signalLastPassiveReading vs detectionThresholds.x), so the partner's contacts are never sent back.</summary>
    public static class CoopContacts
    {
        public const byte G_COOP_SEEN = 40;
        public static bool Shared = true;
        class Seen { public float Sol; public bool Ident; public float At; }
        static readonly Dictionary<int, Seen> _partner = new Dictionary<int, Seen>();
        static int _shownLogged;

        // Identification (read: SensorManager.CalculatePlayerTMA): when timeTrackingContact[i] x signalFromContacts[i] beats a
        // random 500-900. A contact shared by the partner is "detected" on our side, so our tracking time grew (FixedUpdate)
        // and the roll ran with our own signal, even when that was below the detection threshold: our crew identified a
        // contact our sonar could not hear (Raf, 6 Dec: "identifying contacts very quickly"). Our crew now identifies only
        // what our sonar holds; the partner's identification still comes over the data link (s.Ident below).
        static bool _applying; static float _thr = 10f; public static int BlockedIds; static int _blockLogged;
        public static bool AllowIdentify(SensorManager sm, int i)
        {
            if (_applying || !Shared || !CoopMatch.On || sm == null || i < Duel.HostileStart || i >= Duel.HostileStart + Duel.HostileCount) return true;
            if (!PartnerHolds(i) || OwnHolds(sm, i, _thr)) return true;
            BlockedIds++;
            if (_blockLogged++ < 10) { Vessel[] ev = GameDataManager.enemyvesselsonlevel; Duel.Log("~Co-op: no identification of [" + i + "] " + (ev != null && i < ev.Length && ev[i] != null ? ev[i].databaseshipdata.shipclass : "?") + " by our crew: only our partner holds it"); }
            return false;
        }

        public static void Reset() { _partner.Clear(); _shownLogged = 0; BlockedIds = 0; _blockLogged = 0; }

        public static bool PartnerHolds(int i)
        {
            Seen s;
            return Shared && CoopMatch.On && _partner.TryGetValue(i, out s) && Time.time - s.At < 20f;
        }

        static bool OwnHolds(SensorManager sm, int i, float threshold)
        {
            if (!sm.detectedByPlayer[i]) return false;
            if (!PartnerHolds(i)) return true; // the game's own verdict
            float[] sig = sm.signalLastPassiveReading;
            return sig != null && i < sig.Length && sig[i] > threshold;
        }

        /// <summary>SonarCheck postfix (normal pass): send ours, then show the partner's.</summary>
        public static void AfterSonarCheck(SensorManager sm)
        {
            if (!Shared || !CoopMatch.On || sm == null || sm.detectedByPlayer == null || Duel.Session == null) return;
            float threshold = 10f;
            try { threshold = ((Vector2)Traverse.Create(sm).Field("detectionThresholds").GetValue()).x; } catch (System.Exception) { }
            _thr = threshold;
            int a = Duel.HostileStart, b = Duel.HostileStart + Duel.HostileCount;
            List<int> idx = new List<int>(); List<float> sol = new List<float>(); List<bool> idn = new List<bool>();
            for (int i = a; i < b && i < sm.detectedByPlayer.Length; i++)
            {
                if (!OwnHolds(sm, i, threshold)) continue;
                idx.Add(i); sol.Add(sm.solutionQualityOfContacts != null && i < sm.solutionQualityOfContacts.Length ? sm.solutionQualityOfContacts[i] : 0f);
                idn.Add(sm.identifiedByPlayer != null && i < sm.identifiedByPlayer.Length && sm.identifiedByPlayer[i]);
            }
            Duel.Session.SendGame(G_COOP_SEEN, w => { w.Write(idx.Count); for (int k = 0; k < idx.Count; k++) { w.Write(idx[k]); w.Write(sol[k]); w.Write(idn[k]); } }, false);
            Vessel[] ev = GameDataManager.enemyvesselsonlevel;
            foreach (KeyValuePair<int, Seen> kv in _partner)
            {
                int i = kv.Key; Seen s = kv.Value;
                if (Time.time - s.At >= 20f || i >= sm.detectedByPlayer.Length || ev == null || i >= ev.Length || ev[i] == null || ev[i].isSinking) continue;
                if (!sm.detectedByPlayer[i])
                {
                    sm.ContactDetected(i, "SONAR");
                    if (_shownLogged++ < 20) Duel.Log("Co-op: " + ev[i].databaseshipdata.shipclass + " [" + i + "] on our map from our partner's sonar");
                }
                if (s.Ident && sm.identifiedByPlayer != null && i < sm.identifiedByPlayer.Length && !sm.identifiedByPlayer[i]) { _applying = true; try { sm.ContactIdentified(i); } finally { _applying = false; } }
                if (sm.solutionQualityOfContacts != null && i < sm.solutionQualityOfContacts.Length && sm.solutionQualityOfContacts[i] < s.Sol) sm.solutionQualityOfContacts[i] = s.Sol;
                if (!OwnHolds(sm, i, threshold)) CoopMap.Tma(sm, i); // our sonar doesn't update it: place it from the partner's solution
            }
        }

        public static bool OnMessage(byte type, BinaryReader r)
        {
            if (type != G_COOP_SEEN) return false;
            int n = r.ReadInt32();
            if (n < 0 || n > 32) return true;
            for (int k = 0; k < n; k++)
            {
                int i = r.ReadInt32(); float s = r.ReadSingle(); bool id = r.ReadBoolean();
                if (Duel.Session.LastSender == Duel.Session.MyId) continue;
                Seen e; if (!_partner.TryGetValue(i, out e)) { e = new Seen(); _partner[i] = e; }
                e.Sol = s; e.Ident = id; e.At = Time.time;
            }
            return true;
        }
    }
}

namespace ColdWatersMP
{
    /// <summary>After-action report in co-op: the game lists every vessel of the enemy list (UIFunctions.GetEngagedContactsList),
    /// so the partner's sub showed as an enemy that "ESCAPED" (6 Dec). The partner's puppet and the decoy-ghost slots
    /// are left out for that call (see below).</summary>
    [HarmonyPatch(typeof(UIFunctions), "GetEngagedContactsList")]
    static class Patch_Coop_AfterActionReport
    {
        // The list skips BIOLOGIC vessels; for this call the puppet and ghost slots get their own copy of their ship data marked
        // BIOLOGIC (the shared class data is not touched; indexes stay as they are, GetShipStatus uses them).
        static readonly MethodInfo Clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        static void Prefix(out List<KeyValuePair<Vessel, DatabaseShipData>> __state)
        {
            __state = null;
            Vessel[] ev = GameDataManager.enemyvesselsonlevel;
            // Not CoopMatch.On: the report is built after Leave Combat, when the mission-end code has already cleared it; the
            // enemy-list layout (HostileCount > 0 only in co-op) stays until the next mission loads.
            if (ev == null || Duel.HostileCount == 0) return;
            __state = new List<KeyValuePair<Vessel, DatabaseShipData>>();
            for (int i = 0; i < Duel.HostileStart && i < ev.Length; i++)
            {
                Vessel v = ev[i];
                if (v == null || v.databaseshipdata == null) continue;
                DatabaseShipData c = (DatabaseShipData)Clone.Invoke(v.databaseshipdata, null);
                c.shipType = "BIOLOGIC";
                __state.Add(new KeyValuePair<Vessel, DatabaseShipData>(v, v.databaseshipdata));
                v.databaseshipdata = c;
            }
        }
        static System.Exception Finalizer(System.Exception __exception, List<KeyValuePair<Vessel, DatabaseShipData>> __state)
        {
            if (__state != null) foreach (KeyValuePair<Vessel, DatabaseShipData> kv in __state) if (kv.Key != null) kv.Key.databaseshipdata = kv.Value;
            return __exception;
        }
    }
}

namespace ColdWatersMP
{
    /// <summary>AI helicopters hunt the nearer player in co-op (see Coop.HeloTarget). Decision reads only: dipping-sonar
    /// hearing and its range check, the waypoint on the target, depth-bomb conditions, the dropped torpedo's run and search
    /// depth. The event-camera reads (DropTorpedo's first, DropDepthBomb, DropSonobuoy) and the mast check (Update) stay
    /// the real player's.</summary>
    [HarmonyPatch]
    static class Patch_Coop_HeloReads
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Helicopter), "CheckDippingSonar");
            yield return AccessTools.Method(typeof(Helicopter), "SetPlayerPositionAsWaypoint");
            yield return AccessTools.Method(typeof(Helicopter), "CanUseDepthBombs");
            yield return AccessTools.Method(typeof(Helicopter), "DropTorpedo");
            yield return AccessTools.Method(typeof(Helicopter), "DropDepthBomb"); // context only: the bomb's fuse (Projectile_DepthCharge.Start) is the target's depth
        }

        static void Prefix(Helicopter __instance, out Helicopter __state) { __state = Coop.EnterHelo(__instance); }
        static System.Exception Finalizer(System.Exception __exception, Helicopter __state) { Coop.LeaveHelo(__state); return __exception; }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            bool drop = original.Name == "DropTorpedo", bomb = original.Name == "DropDepthBomb";
            return Coop.Redirect(code, "Helicopter." + original.Name, (l, i) => !bomb && (!drop || Coop.Ahead(l, i, 8, c => c.opcode == System.Reflection.Emit.OpCodes.Stfld && c.operand is FieldInfo && (((FieldInfo)c.operand).Name == "cruiseYValue" || ((FieldInfo)c.operand).Name == "searchYValue"))));
        }
    }
}

namespace ColdWatersMP
{
    /// <summary>Leaving combat (MissionManager.HaveContact: "VESSELS NEARBY" blocks Leave Combat in a campaign, 6 Dec): the
    /// partner's puppet and the decoy-ghost slots are not contacts to sail away from. Same trick as the after-action
    /// report: for that call they count as BIOLOGIC, which the check skips.</summary>
    [HarmonyPatch(typeof(MissionManager), "HaveContact")]
    static class Patch_Coop_LeaveCombat
    {
        static readonly MethodInfo Clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        static void Prefix(out List<KeyValuePair<Vessel, DatabaseShipData>> __state)
        {
            __state = null;
            Vessel[] ev = GameDataManager.enemyvesselsonlevel;
            if (ev == null || Duel.HostileCount == 0) return;
            __state = new List<KeyValuePair<Vessel, DatabaseShipData>>();
            for (int i = 0; i < Duel.HostileStart && i < ev.Length; i++)
            {
                Vessel v = ev[i];
                if (v == null || v.databaseshipdata == null) continue;
                DatabaseShipData c = (DatabaseShipData)Clone.Invoke(v.databaseshipdata, null);
                c.shipType = "BIOLOGIC";
                __state.Add(new KeyValuePair<Vessel, DatabaseShipData>(v, v.databaseshipdata));
                v.databaseshipdata = c;
            }
        }
        static System.Exception Finalizer(System.Exception __exception, List<KeyValuePair<Vessel, DatabaseShipData>> __state)
        {
            if (__state != null) foreach (KeyValuePair<Vessel, DatabaseShipData> kv in __state) if (kv.Key != null) kv.Key.databaseshipdata = kv.Value;
            return __exception;
        }
    }
}

namespace ColdWatersMP
{
    using BepInEx;

    /// <summary>Co-op campaign v1 (6 Dec): the guest's sub carries its stores and hull damage from one encounter of the
    /// host's campaign to the next, kept in BepInEx\cwmp-coop-guest.txt. Fresh sub when: another campaign, another class,
    /// the guest's sub was lost, the host loaded an earlier save, or the host's stores went up since the last encounter
    /// (a port visit: resupplied and repaired). Restored where the game restores a campaign player's sub
    /// (PlayerFunctions.InitialiseWeapons, after the tubes are built, before their pictures are drawn).</summary>
    public static class CoopGuest
    {
        // ---- in the match message (host -> client) ----
        public static bool HostCampaignPending;   // host: Duel.BeforeLoadLevel, a co-op campaign encounter
        public static bool Campaign;              // this match is an encounter of the host's campaign
        public static string Key = "";            // the host's campaign (save file + commander)
        public static int HostStores;             // the host's torpedoes + noisemakers at the start of this encounter
        public static float HostSeconds;          // the host's campaign time played

        static int Sum(int[] a) { int s = 0; if (a != null) foreach (int x in a) s += x; return s; }

        public static void HostFill()
        {
            Campaign = false;
            if (!HostCampaignPending) return;
            HostCampaignPending = false;
            try
            {
                CampaignManager cm = UIFunctions.globaluifunctions.campaignmanager;
                PlayerCampaignData p = cm.playercampaigndata;
                Key = (cm.campaignSaveFileName ?? "") + "|" + (cm.commanderName ?? "");
                HostStores = Sum(p.playerTorpeodesOnBoard) + Sum(p.playerVLSTorpeodesOnBoard) + p.playerNoisemakersOnBoard;
                HostSeconds = p.secondsCampaignPlayed;
                Campaign = true;
                Duel.Log("Co-op campaign: sent to the guest: campaign " + Key + ", our stores " + HostStores + ", time played " + HostSeconds.ToString("F0") + " s");
            }
            catch (System.Exception ex) { Duel.Log("~Co-op campaign key failed: " + ex.Message); }
        }

        public static void Write(BinaryWriter w) { w.Write(Campaign); w.Write(Key ?? ""); w.Write(HostStores); w.Write(HostSeconds); }

        public static void Read(BinaryReader r)
        {
            Campaign = false;
            if (r.BaseStream.Position >= r.BaseStream.Length) return;
            Campaign = r.ReadBoolean(); Key = r.ReadString(); HostStores = r.ReadInt32(); HostSeconds = r.ReadSingle();
            if (Campaign) Duel.Log("Co-op campaign: the host's campaign " + Key + ", host stores " + HostStores + ", time played " + HostSeconds.ToString("F0") + " s");
        }

        // ---- the guest's saved sub ----
        class State
        {
            public string Key = "", Class = ""; public int HostStoresAtStart; public float HostSeconds; public bool Lost;
            public int[] Torps, Vls, Tubes, InTube; public int Noisemakers, Decoys; public float Damage;
            public float[] Flood, FloodTotal; public bool[] Broken; // flooding per compartment; systems destroyed (as the campaign keeps them)
        }

        static string FilePath { get { return Path.Combine(Paths.BepInExRootPath, "cwmp-coop-guest.txt"); } }
        static string Ints(int[] a) { if (a == null) return "-"; string[] s = new string[a.Length]; for (int i = 0; i < a.Length; i++) s[i] = a[i].ToString(); return string.Join(",", s); }
        static int[] ParseInts(string s) { if (s == "-" || s == null) return null; if (s.Length == 0) return new int[0]; string[] p = s.Split(','); int[] a = new int[p.Length]; for (int i = 0; i < p.Length; i++) a[i] = int.Parse(p[i]); return a; }
        static string F(float f) { return f.ToString("R", System.Globalization.CultureInfo.InvariantCulture); }
        static float PF(string s) { return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture); }

        static void Save(State s)
        {
            string[] l = {
                "# Cold Waters MP: the co-op guest's sub in the host's campaign (deleting this file gives a fresh sub)",
                "key=" + s.Key, "class=" + s.Class, "hoststores=" + s.HostStoresAtStart, "hostseconds=" + F(s.HostSeconds), "lost=" + s.Lost,
                "torpedoes=" + Ints(s.Torps), "vls=" + Ints(s.Vls), "tubes=" + Ints(s.Tubes), "intube=" + Ints(s.InTube),
                "noisemakers=" + s.Noisemakers, "decoys=" + s.Decoys, "damage=" + F(s.Damage),
                "flooding=" + Floats(s.Flood), "floodingtotal=" + Floats(s.FloodTotal), "broken=" + Bools(s.Broken) };
            File.WriteAllLines(FilePath, l);
        }

        static State Load()
        {
            if (!File.Exists(FilePath)) return null;
            State s = new State();
            foreach (string line in File.ReadAllLines(FilePath))
            {
                int e = line.IndexOf('='); if (line.StartsWith("#") || e < 0) continue;
                string k = line.Substring(0, e), v = line.Substring(e + 1);
                switch (k)
                {
                    case "key": s.Key = v; break; case "class": s.Class = v; break;
                    case "hoststores": s.HostStoresAtStart = int.Parse(v); break; case "hostseconds": s.HostSeconds = PF(v); break;
                    case "lost": s.Lost = v == "True"; break;
                    case "torpedoes": s.Torps = ParseInts(v); break; case "vls": s.Vls = ParseInts(v); break;
                    case "tubes": s.Tubes = ParseInts(v); break; case "intube": s.InTube = ParseInts(v); break;
                    case "noisemakers": s.Noisemakers = int.Parse(v); break; case "decoys": s.Decoys = int.Parse(v); break;
                    case "damage": s.Damage = PF(v); break;
                    case "flooding": s.Flood = ParseFloats(v); break; case "floodingtotal": s.FloodTotal = ParseFloats(v); break;
                    case "broken": s.Broken = ParseBools(v); break;
                }
            }
            return s;
        }

        static bool Guest { get { return CoopMatch.On && Campaign && Duel.Session != null && !Duel.Session.IsHost; } }
        static bool _applied; static float _saveAt; static bool _lostSaved;
        public static int Restores;

        public static void Reset() { _applied = false; _saveAt = 0f; _lostSaved = false; _pendingDamage = null; }

        /// <summary>PlayerFunctions.InitialiseWeapons, where a campaign player's stores are restored.</summary>
        public static void Apply()
        {
            if (!Guest || _applied) return;
            _applied = true;
            try
            {
                Vessel me = GameDataManager.playervesselsonlevel[0];
                WeaponSource ws = me.vesselmovement.weaponSource;
                string cls = me.databaseshipdata.shipPrefabName;
                State s = Load();
                string why = s == null ? "first encounter" : s.Key != Key ? "another campaign" : s.Class != cls ? "another sub class (was " + s.Class + ")"
                    : s.Lost ? "the last sub was lost" : HostSeconds + 1f < s.HostSeconds ? "the host loaded an earlier save"
                    : HostStores > s.HostStoresAtStart ? "the host has been in port (stores " + s.HostStoresAtStart + " -> " + HostStores + "): resupplied and repaired" : null;
                if (why != null) { Duel.SayPublic("Co-op campaign: fresh " + me.databaseshipdata.shipclass + " (" + why + ")"); return; }
                if (!Same(s.Torps, ws.currentTorpsOnBoard) || !Same(s.Tubes, ws.tubeStatus) || !Same(s.InTube, ws.weaponInTube) || (ws.hasVLS && !Same(s.Vls, ws.vlsCurrentTorpsOnBoard)))
                { Duel.SayPublic("Co-op campaign: fresh sub (saved stores don't fit this boat)"); return; }
                ws.currentTorpsOnBoard = (int[])s.Torps.Clone();
                if (ws.hasVLS && s.Vls != null) ws.vlsCurrentTorpsOnBoard = (int[])s.Vls.Clone();
                int[] def = (int[])ws.weaponInTube.Clone(); // the boat's default load, per tube
                ws.tubeStatus = (int[])s.Tubes.Clone(); ws.weaponInTube = (int[])s.InTube.Clone();
                // Between encounters the crew reloads: a tube saved empty or still draining after a shot (-100: the drain timer
                // isn't saved, so it would never finish; seen 6 Dec) gets its default weapon from the spare stock. The totals
                // (currentTorpsOnBoard counts the tubes too) don't change. Read: LoadWeapon looks for weaponInTube -10 (empty);
                // WeaponSource.Update sets weaponInTube = tubeStatus when a reload completes.
                int reloaded = 0;
                for (int i = 0; i < ws.weaponInTube.Length; i++)
                {
                    if (ws.weaponInTube[i] >= 0 || ws.tubeStatus[i] == -200) continue; // loaded, or destroyed (-200, read)
                    int d = def[i];
                    int spare = d >= 0 && d < ws.currentTorpsOnBoard.Length ? ws.currentTorpsOnBoard[d] : 0;
                    if (d >= 0) foreach (int w in ws.weaponInTube) if (w == d) spare--;
                    if (spare > 0) { ws.weaponInTube[i] = d; ws.tubeStatus[i] = d; reloaded++; }
                    else ws.weaponInTube[i] = -10;
                }
                if (reloaded > 0) Duel.Log("Co-op campaign: " + reloaded + " tube(s) reloaded between encounters");
                ws.noisemakersOnBoard = s.Noisemakers; ws.towedDecoysOnBoard = s.Decoys;
                if (me.damagesystem != null) me.damagesystem.shipCurrentDamagePoints = s.Damage;
                // Systems and flooding: at battlestations (set here they were reset again before the fight, seen 6 Dec).
                _pendingDamage = s;
                string dmgNote = BrokenNames(s).Length > 0 ? ", out of action: " + BrokenNames(s) : "";
                Restores++;
                float dmg = me.damagesystem != null && me.damagesystem.shipTotalDamagePoints > 0f ? s.Damage / me.damagesystem.shipTotalDamagePoints * 100f : 0f;
                Duel.SayPublic("Co-op campaign: your " + me.databaseshipdata.shipclass + " as you left it: " + (Sum(s.Torps) + Sum(s.Vls)) + " weapons aboard (tubes included), " + s.Noisemakers + " noisemakers, hull damage " + dmg.ToString("F0") + "%" + dmgNote);
            }
            catch (System.Exception ex) { Duel.Log("Co-op campaign restore failed (fresh sub): " + ex.Message); }
        }

        /// <summary>Flooding and destroyed systems, the way CampaignManager.GetPlayerCampaignData restores them (read): flooding
        /// arrays copied; a destroyed system is marked offline and knocked out for good (KnockoutSubsystem(name, true)); for
        /// TUBES only the repair timer is set (10000 = destroyed), the tubes themselves carry status -200.</summary>
        static string RestoreDamage(State s)
        {
            DamageControl dc = UIFunctions.globaluifunctions.playerfunctions.damagecontrol;
            if (dc == null) return "";
            string note = "";
            if (s.Flood != null && dc.compartmentCurrentFlooding != null && s.Flood.Length == dc.compartmentCurrentFlooding.Length
                && s.FloodTotal != null && dc.compartmentTotalFlooding != null && s.FloodTotal.Length == dc.compartmentTotalFlooding.Length)
            {
                float f = 0f;
                for (int i = 0; i < s.Flood.Length; i++) { dc.compartmentCurrentFlooding[i] = s.Flood[i]; dc.compartmentTotalFlooding[i] = s.FloodTotal[i]; f += s.Flood[i]; }
                if (f > 0f) note += ", flooding kept";
            }
            if (s.Broken != null && dc.damageControlCurrentTimers != null && s.Broken.Length == dc.damageControlCurrentTimers.Length)
            {
                List<DatabaseSubsystemsData> subs = UIFunctions.globaluifunctions.database.databasesubsystemsdata;
                List<string> names = new List<string>();
                for (int i = 0; i < s.Broken.Length && i < subs.Count; i++)
                {
                    if (!s.Broken[i]) continue;
                    string n = subs[i].subsystem;
                    if (dc.subsystemOffline != null && i < dc.subsystemOffline.Length) dc.subsystemOffline[i] = true;
                    if (n != "TUBES") dc.KnockoutSubsystem(n, true);
                    else dc.damageControlCurrentTimers[DamageControl.GetSubsystemIndex("TUBES")] = 10000f;
                    names.Add(n);
                }
                if (names.Count > 0) note += ", out of action: " + string.Join(", ", names.ToArray());
            }
            return note;
        }

        static State _pendingDamage;
        static string BrokenNames(State s)
        {
            List<string> n = new List<string>();
            try { List<DatabaseSubsystemsData> subs = UIFunctions.globaluifunctions.database.databasesubsystemsdata; if (s.Broken != null) for (int i = 0; i < s.Broken.Length && i < subs.Count; i++) if (s.Broken[i]) n.Add(subs[i].subsystem); }
            catch (System.Exception) { }
            return string.Join(", ", n.ToArray());
        }

        static string Floats(float[] a) { if (a == null) return "-"; string[] s = new string[a.Length]; for (int i = 0; i < a.Length; i++) s[i] = F(a[i]); return string.Join(",", s); }
        static float[] ParseFloats(string s) { if (s == "-" || s == null) return null; if (s.Length == 0) return new float[0]; string[] p = s.Split(','); float[] a = new float[p.Length]; for (int i = 0; i < p.Length; i++) a[i] = PF(p[i]); return a; }
        static string Bools(bool[] a) { if (a == null) return "-"; char[] c = new char[a.Length]; for (int i = 0; i < a.Length; i++) c[i] = a[i] ? '1' : '0'; return new string(c); }
        static bool[] ParseBools(string s) { if (s == "-" || s == null) return null; bool[] a = new bool[s.Length]; for (int i = 0; i < s.Length; i++) a[i] = s[i] == '1'; return a; }

        /// <summary>Dev key (Ctrl+Shift+F12): damage our own sub for testing the carry-over: +20% hull damage and one more
        /// system knocked out for good (the next one in the game's list that still works, never TUBES).</summary>
        public static void DevDamageSelf()
        {
            Vessel me = GameDataManager.playervesselsonlevel[0];
            if (me == null || me.damagesystem == null) return;
            me.damagesystem.shipCurrentDamagePoints += 0.2f * me.damagesystem.shipTotalDamagePoints;
            DamageControl dc = UIFunctions.globaluifunctions.playerfunctions.damagecontrol;
            List<DatabaseSubsystemsData> subs = UIFunctions.globaluifunctions.database.databasesubsystemsdata;
            string hit = "none";
            for (int i = 0; dc != null && i < subs.Count && dc.damageControlCurrentTimers != null && i < dc.damageControlCurrentTimers.Length; i++)
                if (subs[i].subsystem != "TUBES" && dc.damageControlCurrentTimers[i] != 10000f) { dc.KnockoutSubsystem(subs[i].subsystem, true); hit = subs[i].subsystem; break; }
            Duel.SayPublic("Dev: own sub damaged: hull " + (me.damagesystem.shipCurrentDamagePoints / me.damagesystem.shipTotalDamagePoints * 100f).ToString("F0") + "%, knocked out " + hit);
        }

        static bool Same(int[] a, int[] b) { return a == null ? b == null || b.Length == 0 : b != null && a.Length == b.Length; }

        /// <summary>Guest, in a co-op campaign encounter: keep the file current (every 10 s; lost when the sub sinks).</summary>
        public static void Tick()
        {
            if (!Guest || !Duel.InDuel) return;
            if (_pendingDamage != null)
            {
                if (!Duel.InCombat) return; // no saving before the carried-over damage is back
                State p = _pendingDamage; _pendingDamage = null;
                try { string n = RestoreDamage(p); if (n.Length > 0) Duel.Log("Co-op campaign: damage carried over at battlestations" + n); }
                catch (System.Exception ex) { Duel.Log("Co-op campaign damage restore failed: " + ex.Message); }
                _saveAt = Time.realtimeSinceStartup + 10f;
                return;
            }
            if (Time.realtimeSinceStartup < _saveAt || _lostSaved) return;
            _saveAt = Time.realtimeSinceStartup + 10f;
            try
            {
                Vessel me = GameDataManager.playervesselsonlevel[0];
                if (me == null || me.vesselmovement == null || me.vesselmovement.weaponSource == null) return;
                WeaponSource ws = me.vesselmovement.weaponSource;
                State s = new State { Key = Key, Class = me.databaseshipdata.shipPrefabName, HostStoresAtStart = HostStores, HostSeconds = HostSeconds, Lost = me.isSinking,
                    Torps = ws.currentTorpsOnBoard, Vls = ws.hasVLS ? ws.vlsCurrentTorpsOnBoard : null, Tubes = ws.tubeStatus, InTube = ws.weaponInTube,
                    Noisemakers = ws.noisemakersOnBoard, Decoys = ws.towedDecoysOnBoard, Damage = me.damagesystem != null ? me.damagesystem.shipCurrentDamagePoints : 0f };
                DamageControl dc = UIFunctions.globaluifunctions.playerfunctions.damagecontrol;
                if (dc != null)
                {
                    s.Flood = dc.compartmentCurrentFlooding; s.FloodTotal = dc.compartmentTotalFlooding;
                    if (dc.damageControlCurrentTimers != null)
                    {
                        // As CampaignManager.SetPlayerCampaignData (read): a system is destroyed when its repair timer is 10000.
                        s.Broken = new bool[dc.damageControlCurrentTimers.Length];
                        for (int i = 0; i < s.Broken.Length; i++) s.Broken[i] = dc.damageControlCurrentTimers[i] == 10000f;
                    }
                }
                Save(s);
                if (s.Lost) { _lostSaved = true; Duel.Log("Co-op campaign: our sub is lost; the next encounter starts with a fresh one"); }
            }
            catch (System.Exception ex) { Duel.Log("~Co-op campaign save failed: " + ex.Message); _saveAt = Time.realtimeSinceStartup + 60f; }
        }
    }

    /// <summary>Calls CoopGuest.Apply where InitialiseWeapons would call CampaignManager.GetPlayerCampaignData (both paths).</summary>
    [HarmonyPatch(typeof(PlayerFunctions), "InitialiseWeapons")]
    static class Patch_CoopGuest_Restore
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            List<CodeInstruction> l = new List<CodeInstruction>(code);
            int at = -1;
            for (int i = 0; i < l.Count; i++)
                if (l[i].operand is MethodInfo && ((MethodInfo)l[i].operand).Name == "GetPlayerCampaignData") { at = i; break; }
            if (at < 0) { Duel.Log("Co-op campaign: InitialiseWeapons hook not found (guest stores not restored)"); return l; }
            int j = at + 1;
            while (j < l.Count && l[j].labels.Count == 0) j++;
            if (j >= l.Count) { Duel.Log("Co-op campaign: InitialiseWeapons hook target not found"); return l; }
            CodeInstruction call = new CodeInstruction(System.Reflection.Emit.OpCodes.Call, typeof(CoopGuest).GetMethod("Apply"));
            call.labels.AddRange(l[j].labels); l[j].labels.Clear();
            l.Insert(j, call);
            return l;
        }
    }
}

namespace ColdWatersMP
{
    [HarmonyLib.HarmonyPatch(typeof(SensorManager), "ContactIdentified")]
    static class Patch_CoopContacts_Identify
    {
        static bool Prefix(SensorManager __instance, int i) { try { return CoopContacts.AllowIdentify(__instance, i); } catch (System.Exception) { return true; } }
    }
}
