// Cold Waters MP - surface ships as player vessels (docs/SURFACE.md). C# 5 / .NET 3.5.
// DotMod's player ships are "_pl" classes typed SUBMARINE with a 40 ft test depth; the game flags them
// isPlayerSurfaceShip. Each has an AI twin ("_ai", or the plain name) typed as a real ship. In the other players'
// games a ship is shown as its twin, so their torpedoes, missiles, radar, map and ID book treat it as a ship.
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    public static class Ships
    {
        static Dictionary<string, int> _byName;

        /// <summary>A DotMod player ship class name (usn_84_dd_spruance_pl).</summary>
        public static bool IsPlayerShip(string prefab) { return prefab != null && prefab.EndsWith("_pl"); }

        public static bool IsPlayerShip(int cls)
        {
            DatabaseShipData d = Data(cls);
            return d != null && IsPlayerShip(d.shipPrefabName);
        }

        static DatabaseShipData Data(int cls)
        {
            try
            {
                DatabaseShipData[] db = UIFunctions.globaluifunctions.database.databaseshipdata;
                return cls >= 0 && cls < db.Length ? db[cls] : null;
            }
            catch (System.Exception) { return null; }
        }

        static int ByName(string name)
        {
            if (_byName == null)
            {
                _byName = new Dictionary<string, int>();
                DatabaseShipData[] db = UIFunctions.globaluifunctions.database.databaseshipdata;
                for (int i = 0; i < db.Length; i++)
                    if (db[i] != null && db[i].shipPrefabName != null && !_byName.ContainsKey(db[i].shipPrefabName)) _byName[db[i].shipPrefabName] = i;
            }
            int id;
            return _byName.TryGetValue(name, out id) ? id : -1;
        }

        /// <summary>The class to spawn for another player's vessel: the AI twin for a player ship, else the class itself.</summary>
        public static int PuppetClass(int cls)
        {
            DatabaseShipData d = Data(cls);
            if (d == null || !IsPlayerShip(d.shipPrefabName)) return cls;
            string stem = d.shipPrefabName.Substring(0, d.shipPrefabName.Length - 3);
            int twin = ByName(stem + "_ai");
            if (twin < 0) twin = ByName(stem);
            if (twin < 0) { Duel.Log("~WARNING: no AI twin for " + d.shipPrefabName + "; the puppet uses the player class"); return cls; }
            return twin;
        }

        /// <summary>The AI twins of every selectable player ship (for the ID book).</summary>
        public static List<int> Twins(int[] playable)
        {
            List<int> r = new List<int>();
            if (playable == null) return r;
            foreach (int id in playable)
            {
                if (!IsPlayerShip(id)) continue;
                int t = PuppetClass(id);
                if (t != id && !r.Contains(t)) r.Add(t);
            }
            return r;
        }

        /// <summary>Noise difference (dB, after the game's compression) between a player's real class and the class
        /// their puppet was spawned as. The twin of a Spruance is 175 dB self noise, the player's ship 160.</summary>
        public static float NoiseCorrection(int realCls, Vessel puppet, float compression)
        {
            DatabaseShipData real = Data(realCls);
            if (real == null || puppet == null || puppet.databaseshipdata == null || real == puppet.databaseshipdata) return 0f;
            float diff = real.selfnoise - puppet.databaseshipdata.selfnoise;
            return compression != 0f ? diff / compression : diff;
        }
    }

    /// <summary>Towed decoys (Nixie). Only some player ships carry one (US and Australian frigates, destroyers, cruisers,
    /// Iowa), and none of their AI versions, so a ship's puppet had no decoy to seduce the other players' torpedoes.
    /// VesselBuilder builds a vessel's decoy from six class fields; while the mission loads, the AI version borrows the
    /// player ship's values, and gets its own back right after. The decoy's state then follows the network (Duel).</summary>
    public static class Decoys
    {
        class Saved { public int Cls; public int Id; public Vector3 Pos; public string Settings; public float Max, Min; public int Count; }
        static readonly List<Saved> _saved = new List<Saved>();

        public static void Lend(int twin, int player)
        {
            if (twin == player) return;
            DatabaseShipData[] db = UIFunctions.globaluifunctions.database.databaseshipdata;
            DatabaseShipData t = db[twin], p = db[player];
            if (p.towedDecoyID < 0 || t.towedDecoyID >= 0) return;
            foreach (Saved s0 in _saved) if (s0.Cls == twin) return;
            _saved.Add(new Saved { Cls = twin, Id = t.towedDecoyID, Pos = t.towedDecoyPosition, Settings = t.towedDecoySettings, Max = t.towedDecoyMaxSpeed, Min = t.towedDecoyMinSpeed, Count = t.towedDecoyCount });
            t.towedDecoyID = p.towedDecoyID; t.towedDecoyPosition = p.towedDecoyPosition; t.towedDecoySettings = p.towedDecoySettings;
            t.towedDecoyMaxSpeed = p.towedDecoyMaxSpeed; t.towedDecoyMinSpeed = p.towedDecoyMinSpeed; t.towedDecoyCount = p.towedDecoyCount;
            Duel.Log("~Towed decoy: " + t.shipPrefabName + " borrows the decoy of " + p.shipPrefabName + " for this mission's puppet");
        }

        public static void GiveBack()
        {
            if (_saved.Count == 0) return;
            DatabaseShipData[] db = UIFunctions.globaluifunctions.database.databaseshipdata;
            foreach (Saved s in _saved)
            {
                DatabaseShipData t = db[s.Cls];
                t.towedDecoyID = s.Id; t.towedDecoyPosition = s.Pos; t.towedDecoySettings = s.Settings;
                t.towedDecoyMaxSpeed = s.Max; t.towedDecoyMinSpeed = s.Min; t.towedDecoyCount = s.Count;
            }
            _saved.Clear();
        }

        // State byte: 1 deployed, 2 short stay, 4 active (noisemaker on), 8 damaged, 16 destroyed; 0 = none or stowed.
        public static byte State(Vessel v)
        {
            DotModTowedDecoy d = v != null && v.vesselmovement != null ? v.vesselmovement.towedDecoy : null;
            if (d == null) return 0;
            try
            {
                byte b = 0;
                if (d.GetDeployed()) b |= 1;
                if (d.isShortStay) b |= 2;
                if (d.GetDecoyActive()) b |= 4;
                if (d.isDamaged) b |= 8;
                if (d.isDestroyed) b |= 16;
                return b;
            }
            catch (System.Exception) { return 0; }
        }

        /// <summary>Our deployed decoy's position (the end of DotMod's cable trail, where the decoy body is), sent with our state.</summary>
        public static bool Position(Vessel v, out Vector3 pos)
        {
            pos = Vector3.zero;
            DotModTowedDecoy d = v != null && v.vesselmovement != null ? v.vesselmovement.towedDecoy : null;
            if (d == null) return false;
            try
            {
                if (!d.GetDeployed() || d.isDestroyed) return false;
                DotModCustomLineRenderer lr = Traverse.Create(d).Field("lineRenderer").GetValue<DotModCustomLineRenderer>();
                if (lr == null || lr.trailObject == null) return false;
                pos = lr.trailObject.transform.position;
                return true;
            }
            catch (System.Exception) { return false; }
        }

        const float FollowSnapUnits = 0.4f; // ~30 yd

        /// <summary>DotMod's cable is a trail of the towing vessel's own path, with the decoy at its end. A puppet's path
        /// differs from its player's (it snaps when it falls behind, e.g. after a gap or under time compression), so its
        /// trail broke and the decoy ended up elsewhere than in its owner's game (Raf, 29 Nov). When the puppet's decoy is
        /// more than ~30 yd from where its owner's is, its trail is laid straight from the real decoy position to the
        /// ship, and the decoy body put there; smaller differences are left, so the cable still curves after turns.</summary>
        public static void Follow(Opponent o, Vector3 target)
        {
            Vessel v = o.Puppet;
            DotModTowedDecoy d = v != null && v.vesselmovement != null ? v.vesselmovement.towedDecoy : null;
            if (d == null || !d.GetDeployed()) return;
            try
            {
                DotModCustomLineRenderer lr = Traverse.Create(d).Field("lineRenderer").GetValue<DotModCustomLineRenderer>();
                if (lr == null) return;
                List<Vector3> pts = Traverse.Create(lr).Field("points").GetValue<List<Vector3>>();
                if (pts == null || pts.Count < 2) return;
                if (Vector3.Distance(pts[0], target) < FollowSnapUnits) return;
                Vector3 near = pts[pts.Count - 1];
                int n = pts.Count;
                for (int k = 0; k < n; k++) pts[k] = Vector3.Lerp(target, near, k / (float)(n - 1));
                if (lr.trailObject != null) lr.trailObject.transform.position = target;
                if (Duel.Verbose && Time.time - _followLogAt > 10f)
                {
                    _followLogAt = Time.time;
                    Duel.Log("~" + (Duel.Opps.Count > 1 ? o.Label + "'s" : "Opponent's") + " towed decoy moved to where its owner has it (was off by more than 30 yd)");
                }
            }
            catch (System.Exception ex) { if (Time.time - _followLogAt > 10f) { _followLogAt = Time.time; Duel.Log("~Towed decoy follow failed: " + ex.Message); } }
        }
        static float _followLogAt = -100f;

        /// <summary>True while Apply changes a puppet's decoy (DotMod's own local checks may not).</summary>
        public static bool Applying;
        static float _diagAt;

        /// <summary>Make a puppet's decoy match its player's (only what differs, so DotMod's messages and checks run once).</summary>
        public static void Apply(Opponent o, byte want)
        {
            Vessel v = o.Puppet;
            DotModTowedDecoy d = v != null && v.vesselmovement != null ? v.vesselmovement.towedDecoy : null;
            if (d == null) return;
            Applying = true;
            try
            {
                bool destroyed = (want & 16) != 0, damaged = (want & 8) != 0, deployed = (want & 1) != 0, shortStay = (want & 2) != 0, active = (want & 4) != 0;
                // Switch the noisemaker off first: DotMod's SetDecoyActive(false) does nothing on a damaged decoy, so a
                // decoy knocked out by a torpedo stayed a working noisemaker here (duel 28 Nov: a phantom decoy 7 ft above
                // the water kept pulling our torpedoes).
                if (d.GetDecoyActive() && (!active || !deployed || damaged || destroyed)) ForceOff(d);
                if (destroyed != d.isDestroyed) d.SetDestroyed(destroyed);
                if (damaged != d.isDamaged) d.SetDamaged(damaged);
                if (destroyed) return;
                if (deployed != d.GetDeployed() || (deployed && shortStay != d.isShortStay)) d.SetDeployed(deployed, shortStay);
                if (deployed && active != d.GetDecoyActive()) d.SetDecoyActive(active);
                if (Duel.Verbose && active && Time.time - _diagAt > 10f) { _diagAt = Time.time; Diag(o, d); }
                if (want != o.LastDecoy)
                {
                    o.LastDecoy = want;
                    Duel.Log((Duel.Opps.Count > 1 ? o.Label + "'s" : "Opponent's") + " towed decoy: " + (destroyed ? "destroyed" : !deployed ? "stowed" : (shortStay ? "short" : "long") + " tow, " + (active ? "ACTIVE" : "silent")) + (damaged ? ", damaged" : ""));
                }
            }
            catch (System.Exception) { } // before DotMod's Start has run
            finally { Applying = false; }
        }

        /// <summary>The noisemaker off and out of the game's list, as SetDecoyActive(false) does, whatever DotMod's flags say.</summary>
        static void ForceOff(DotModTowedDecoy d)
        {
            if (!d.isDamaged && !d.isDestroyed && d.GetDeployed()) { d.SetDecoyActive(false); if (!d.GetDecoyActive()) return; }
            Noisemaker nm = Traverse.Create(d).Field("noisemaker").GetValue<Noisemaker>();
            if (nm == null) return;
            if (nm.particlesInitialised) nm.DestroyParticles();
            nm.enabled = false;
            SensorManager sm = UIFunctions.globaluifunctions.playerfunctions.sensormanager;
            int i = sm.noisemakerObjects != null ? System.Array.IndexOf(sm.noisemakerObjects, nm) : -1;
            if (i >= 0) sm.RemoveNoiseMakerFromArray(i);
            if (nm.tacMapNoisemakerIcon != null) nm.tacMapNoisemakerIcon.gameObject.SetActive(false);
        }

        /// <summary>What the puppet's decoy really is in our game (duel 28 Nov: active per the owner, but our torpedoes
        /// never went for it).</summary>
        static void Diag(Opponent o, DotModTowedDecoy d)
        {
            try
            {
                Noisemaker nm = Traverse.Create(d).Field("noisemaker").GetValue<Noisemaker>();
                GameObject obj = Traverse.Create(d).Field("decoyObject").GetValue<GameObject>();
                Noisemaker[] list = UIFunctions.globaluifunctions.playerfunctions.sensormanager.noisemakerObjects;
                bool listed = nm != null && list != null && System.Array.IndexOf(list, nm) >= 0;
                float yd = nm != null ? Vector3.Distance(nm.transform.position, o.Puppet.transform.position) * GameDataManager.yardsScale : -1f;
                Duel.Log("~Puppet towed decoy: deployed " + d.GetDeployed() + ", active " + d.GetDecoyActive() + ", damaged " + d.isDamaged
                    + ", noisemaker in list " + listed + ", object shown " + (obj != null && obj.activeInHierarchy) + ", " + yd.ToString("F0") + " yd from the puppet"
                    + (nm != null ? ", depth " + ((1000f - nm.transform.position.y) * GameDataManager.unitsToFeet).ToString("F0") + " ft" : ""));
            }
            catch (System.Exception ex) { Duel.Log("~Puppet towed decoy check failed: " + ex.Message); }
        }
    }

    /// <summary>DotMod damages a towed decoy itself when the towing vessel is faster than the decoy's maximum or slower than
    /// the towed array's minimum (DotModTowedDecoy.Update). A puppet's decoy follows its player's state instead; a local
    /// check against the AI twin's limits could break it in the firer's game, where it has to seduce the torpedoes.</summary>
    [HarmonyPatch(typeof(DotModTowedDecoy), "SetDamaged")]
    static class Patch_TowedDecoy_SetDamaged
    {
        static float _loggedAt = -100f;

        static bool Prefix(bool damaged, Vessel ___vessel)
        {
            if (!damaged || !Duel.InDuel || Decoys.Applying || ___vessel == null || !Duel.IsPuppet(___vessel)) return true;
            if (Time.time - _loggedAt > 10f)
            {
                _loggedAt = Time.time;
                Duel.Log("~Kept the puppet's towed decoy working: DotMod would have damaged it locally (puppet speed "
                    + (___vessel.vesselmovement.shipSpeed.z * 10f).ToString("F1") + " kt, decoy max " + ___vessel.databaseshipdata.towedDecoyMaxSpeed + ", array min " + ___vessel.databaseshipdata.towedArrayMinSpeed + ")");
            }
            return false;
        }
    }

    /// <summary>A towed decoy destroys any torpedo inside its exploder range and is knocked out (Noisemaker.Update; the
    /// player's own: KnockoutSubsystem TOWEDDECOY, one spare used). Target decides: in the owner's game the decoy works
    /// as DotMod made it, and a copy it destroys is reported to the firer (Weapons G_TORP_DECOYED). In the firer's game
    /// the copy of that decoy only seduces torpedoes; it destroys nothing (that would decide it twice, differently).
    /// Before this the owner's decoy killed the copy and the real torpedo swam on (duel 28 Nov).</summary>
    [HarmonyPatch(typeof(Noisemaker), "Update")]
    static class Patch_Noisemaker_Update_TowedDecoy
    {
        struct State { public float Range; public List<Torpedo> Copies; }

        static void Prefix(Noisemaker __instance, out State __state)
        {
            __state = new State { Range = -1f };
            DatabaseCountermeasureData cm = __instance.databasecountermeasuredata;
            if (!Duel.InDuel || cm == null || !cm.isTowedDecoy || cm.decoyExploderRange <= 0f || __instance.vessel == null) return;
            if (Duel.IsPuppet(__instance.vessel))
            {
                __state.Range = cm.decoyExploderRange; // shared class data: back in the postfix, same frame
                cm.decoyExploderRange = 0f;
                return;
            }
            if (!__instance.vessel.playercontrolled || Torpedo.Torpedoes == null) return;
            __state.Copies = new List<Torpedo>();
            foreach (Torpedo t in Torpedo.Torpedoes) if (t != null && !t.destroyMe && Weapons.IsPuppetTorpedo(t)) __state.Copies.Add(t);
        }

        static void Postfix(Noisemaker __instance, State __state)
        {
            if (__state.Range >= 0f) __instance.databasecountermeasuredata.decoyExploderRange = __state.Range;
            if (__state.Copies == null) return;
            foreach (Torpedo t in __state.Copies) if (t != null && t.destroyMe) Weapons.CopyDestroyedByDecoy(t);
        }

        static System.Exception Finalizer(Noisemaker __instance, State __state, System.Exception __exception)
        {
            if (__state.Range >= 0f && __instance != null && __instance.databasecountermeasuredata != null) __instance.databasecountermeasuredata.decoyExploderRange = __state.Range;
            return __exception;
        }
    }

    /// <summary>LoadLevel recounts the mission's helicopters from the enemy ships' aircraft (GetHelicopterNumbers). A
    /// player ship's puppet is an AI ship with helicopters, which would fly as AI hunters in the other games. Multiplayer
    /// missions have no AI aircraft.</summary>
    [HarmonyPatch(typeof(LevelLoadData), "GetHelicopterNumbers")]
    static class Patch_GetHelicopterNumbers
    {
        static void Postfix(LevelLoadData __instance)
        {
            if (!Duel.InDuel) return;
            try
            {
                LevelLoadData d = UIFunctions.globaluifunctions.levelloadmanager.levelloaddata;
                if (d != null && d.numberOfHelicopters != 0) { Duel.Log("~No AI helicopters in multiplayer (the mission's ships carried " + d.numberOfHelicopters + ")"); d.numberOfHelicopters = 0; }
                if (__instance != null) __instance.numberOfHelicopters = 0;
            }
            catch (System.Exception ex) { Duel.Log("~Helicopter count not changed: " + ex.Message); }
        }
    }

    /// <summary>Visual detection (Acoustics.playerHasDetectedWith[1]) is set by IsVesselVisibleByPeriscope while the target
    /// is above water within visual range, and cleared only by DownScopeFunction (lowering the periscope). A ship never
    /// lowers it, so a sub that surfaced near a ship stayed a 95% contact after it dived (Raf, 29 Nov: Chengdu vs LA, sonar
    /// signal -26). Radar and ESM have the same problem: SubmarineFunctions runs CheckPlayerRADAR and CycleThroughESM once,
    /// when the mast reaches the top, and a ship never lowers its masts, so a sub its radar saw on the surface stayed a 95%
    /// radar contact after diving (Raf, 29 Nov: Type 42 vs Guppy). In a duel, after each sonar sweep, a contact held by
    /// visual, radar or ESM is checked again with the game's own rule for that sensor (without its rain dice); one that
    /// fails loses that flag and the game's contact-lost check runs (as ClearDetectionTypes does). Nothing new is detected
    /// here: that still needs the game's own sweep.</summary>
    [HarmonyPatch(typeof(SensorManager), "SonarCheck")]
    static class Patch_SonarCheck_VisualRecheck
    {
        /// <summary>The game's radar rule (CheckPlayerRADAR) for one contact, without its rain dice: terrain clear, within
        /// the own radar's range times the target's radar signature, a sub only above 999.69 (about periscope depth),
        /// a ship above 999.85, never a whale.</summary>
        static bool RadarStillSees(SensorManager sm, Vessel own, Vessel v)
        {
            DatabaseShipData d = v.databaseshipdata, od = own.databaseshipdata;
            if (d == null || od == null || od.radarID < 0 || v.isSinking) return false;
            Opponent po;
            if (SubMasts.IsPuppetSub(v, out po) && !SubMasts.RadarCanSee(own, v, po)) return false;
            if (d.shipType == "BIOLOGIC") return false;
            float y = v.transform.position.y;
            if (d.shipType == "SUBMARINE" ? y < 999.69f : y < 999.85f) return false;
            if (!sm.CheckIfSensorClearOfTerrain(v.transform, own.transform)) return false;
            float sig = d.radarSignature == "MEDIUM" ? 0.6f : d.radarSignature == "SMALL" ? 0.4f : d.radarSignature == "VERY SMALL" ? 0.2f : 1f;
            float range = UIFunctions.globaluifunctions.database.databaseradardata[od.radarID].radarRange * sig;
            return Vector3.Distance(own.transform.position, v.transform.position) * GameDataManager.yardsScale < range;
        }

        /// <summary>The game's ESM rule (CycleThroughESM / CheckESMAtPosition) for one contact, without the rain dice: it has
        /// a radar, is not sinking, a sub only near the surface (above 999.69), terrain clear, within its radar's range.</summary>
        static bool EsmStillHears(SensorManager sm, Vessel own, Vessel v)
        {
            DatabaseShipData d = v.databaseshipdata;
            if (d == null || d.radarID < 0 || v.isSinking) return false;
            Opponent po;
            if (SubMasts.IsPuppetSub(v, out po) && !SubMasts.EsmCanHear(po)) return false;
            if (d.shipType == "SUBMARINE" && v.transform.position.y < 999.69f) return false;
            if (!sm.CheckIfSensorClearOfTerrain(v.transform, own.transform)) return false;
            float range = UIFunctions.globaluifunctions.database.databaseradardata[d.radarID].radarRange;
            return Vector3.Distance(own.transform.position, v.transform.position) * GameDataManager.yardsScale < range;
        }

        static void Postfix(SensorManager __instance)
        {
            if (!Duel.InDuel) return;
            try
            {
                Vessel[] ev = GameDataManager.enemyvesselsonlevel;
                Vessel own = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
                if (ev == null || own == null) return;
                for (int i = 0; i < ev.Length; i++)
                {
                    Vessel v = ev[i];
                    if (v == null || v.acoustics == null || v.acoustics.playerHasDetectedWith == null || v.acoustics.playerHasDetectedWith.Length < 2) continue;
                    bool[] f = v.acoustics.playerHasDetectedWith;
                    string name = v.databaseshipdata != null ? v.databaseshipdata.shipPrefabName : "?";
                    if (f[1])
                    {
                        f[1] = false;
                        if (!__instance.IsVesselVisibleByPeriscope(i))
                        {
                            Duel.Log("~Visual contact on slot " + i + " (" + name + ") no longer in sight");
                            __instance.CheckIfContactLost(i, "VISUAL", false);
                        }
                    }
                    if (f.Length > 2 && f[2] && !RadarStillSees(__instance, own, v))
                    {
                        f[2] = false;
                        Duel.Log("~Radar contact on slot " + i + " (" + name + ") no longer on radar");
                        __instance.CheckIfContactLost(i, "RADAR", false);
                    }
                    if (f.Length > 3 && f[3] && !EsmStillHears(__instance, own, v))
                    {
                        f[3] = false;
                        Duel.Log("~ESM contact on slot " + i + " (" + name + ") no longer transmitting in range");
                        __instance.CheckIfContactLost(i, "ESM", false);
                    }
                }
            }
            catch (System.Exception ex) { Duel.Log("~Visual recheck failed: " + ex.Message); }
        }
    }
    /// <summary>Another player's sub on our radar and ESM (Raf, 29 Nov). The game's player radar sees any sub hull above
    /// 999.69 (about periscope depth), and ESM hears any sub that high, masts or not; against the AI that hardly matters.
    /// The AI's radar finds the player by their masts (SensorManager.FixedUpdate: hull surfaced 0.6, each raised mast
    /// +0.04, radar mast up +1.5 x radar visibility, times the radar's range; the threshold meter). Same rule here for a
    /// player's sub: DotMod's size factor (SizeFactor) against our radar's range, a new contact with a 50% chance per
    /// sweep; ESM hears it only when its radar mast is up.
    /// During the game's own radar and ESM sweeps a sub that fails is held just below 999.69 so the game skips it.</summary>
    public static class SubMasts
    {
        public static bool IsPuppetSub(Vessel v, out Opponent o)
        {
            o = Duel.InDuel && v != null ? Duel.ByPuppet(v) : null;
            return o != null && v.databaseshipdata != null && v.databaseshipdata.shipType == "SUBMARINE";
        }

        static int Count(byte b) { int n = 0; for (int k = 0; k < 8; k++) if ((b & (1 << k)) != 0) n++; return n; }

        /// <summary>DotMod's size factor for the player's sub (SensorManager.FixedUpdate, the threshold meter): 0.6 with the
        /// hull surfaced, +0.04 per raised mast, +1.5 x its radar's visibility with the radar mast up; times the distance
        /// to the closest surface ship in km, capped at 1.5. That ship's radar finds it inside radar range x factor (and
        /// then with a 50% chance per check, Hide). The distance appears on both sides, so in effect this asks whether the
        /// mast profile is over a threshold set by the radar's range: the line on the sub player's meter.</summary>
        public static float SizeFactor(Vessel own, Vessel v, Opponent o)
        {
            float s = 0f;
            if (v.transform.position.y > v.databaseshipdata.submergedat) s = 0.6f;
            s += 0.04f * Count(o.Masts);
            if ((o.Masts & 4) != 0 && v.databaseshipdata.radarID >= 0)
                s += 1.5f * UIFunctions.globaluifunctions.database.databaseradardata[v.databaseshipdata.radarID].radarVisibility;
            float yd = Vector3.Distance(own.transform.position, v.transform.position) * GameDataManager.yardsScale;
            s *= yd * 0.9144f / 1000f;
            return Mathf.Min(s, 1.5f);
        }

        public static bool RadarCanSee(Vessel own, Vessel v, Opponent o)
        {
            if (own == null || own.databaseshipdata == null || own.databaseshipdata.radarID < 0) return false;
            float s = SizeFactor(own, v, o);
            if (s <= 0f) return false;
            float range = UIFunctions.globaluifunctions.database.databaseradardata[own.databaseshipdata.radarID].radarRange * s;
            return Vector3.Distance(own.transform.position, v.transform.position) * GameDataManager.yardsScale < range;
        }
        public static bool EsmCanHear(Opponent o) { return (o.Masts & 4) != 0; }

        static readonly List<KeyValuePair<Transform, float>> _held = new List<KeyValuePair<Transform, float>>();

        /// <summary>Before a radar (radar true) or ESM sweep: hold every player sub that fails the rule just below 999.69.</summary>
        public static void Hide(bool radar)
        {
            _held.Clear();
            if (!Duel.InDuel) return;
            Vessel own = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
            foreach (Opponent o in Duel.InGame)
            {
                Vessel v = o.Puppet; Opponent po;
                if (v == null || !IsPuppetSub(v, out po)) continue;
                Vector3 p = v.transform.position;
                if (p.y < 999.69f) continue;
                bool pass = radar ? RadarCanSee(own, v, o) : EsmCanHear(o);
                // a new radar contact: DotMod's 50% chance per check (a contact already on radar stays while it passes)
                if (pass && radar && !(v.acoustics != null && v.acoustics.playerHasDetectedWith != null && v.acoustics.playerHasDetectedWith.Length > 2 && v.acoustics.playerHasDetectedWith[2]))
                    pass = Random.value < 0.5f;
                if (pass) continue;
                _held.Add(new KeyValuePair<Transform, float>(v.transform, p.y));
                p.y = 999.6f; v.transform.position = p;
            }
        }

        public static void Restore()
        {
            foreach (KeyValuePair<Transform, float> kv in _held)
                if (kv.Key != null) { Vector3 p = kv.Key.position; p.y = kv.Value; kv.Key.position = p; }
            _held.Clear();
        }
    }

    [HarmonyPatch(typeof(SensorManager), "CheckPlayerRADAR")]
    static class Patch_CheckPlayerRADAR_SubMasts
    {
        static void Prefix() { try { SubMasts.Hide(true); } catch (System.Exception ex) { Duel.Log("~Radar mast rule failed: " + ex.Message); } }
        static void Postfix() { SubMasts.Restore(); }
    }

    [HarmonyPatch(typeof(SensorManager), "CycleThroughESM")]
    static class Patch_CycleThroughESM_SubMasts
    {
        static void Prefix() { try { SubMasts.Hide(false); } catch (System.Exception ex) { Duel.Log("~ESM mast rule failed: " + ex.Message); } }
        static void Postfix() { SubMasts.Restore(); }
    }
    /// <summary>A towed decoy's map icon (Raf, 29 Nov): the game blinks every noisemaker icon (MapContact.flashIconTime,
    /// only wake bubbles are exempt), and a towed decoy stays out all match, so it blinked all match; it also drew as large
    /// as a fresh noisemaker. In a duel a towed decoy's icon is steady and at 60% size (localScale: the map zoom sets
    /// sizeDelta, so the scale stays).</summary>
    [HarmonyPatch(typeof(SensorManager), "AddNoiseMakerToArray")]
    static class Patch_TowedDecoyIcon
    {
        const float Scale = 0.6f;
        static void Postfix(Noisemaker objectToAdd)
        {
            try
            {
                if (!Duel.InDuel || objectToAdd == null || objectToAdd.databasecountermeasuredata == null || !objectToAdd.databasecountermeasuredata.isTowedDecoy) return;
                MapContact icon = objectToAdd.tacMapNoisemakerIcon;
                if (icon == null) return;
                icon.enabled = false; // MapContact.FixedUpdate only blinks the icon
                if (icon.shipDisplayIcon != null) icon.shipDisplayIcon.gameObject.SetActive(true);
                if (icon.shipRectTransform != null) icon.shipRectTransform.localScale = new Vector3(Scale, Scale, 1f);
            }
            catch (System.Exception ex) { Duel.Log("~Towed decoy icon change failed: " + ex.Message); }
        }
    }
    /// <summary>DotMod's English message log has no line for "TowedDecoyUnavaliable" (DotModTowedDecoy.SetDeployed: the
    /// speed is not at least 3 kt inside the decoy's towing limits), so the raw key was shown (Raf, 29 Nov). Supply it
    /// when the dictionary has nothing for it (DotMod's files stay untouched; a translation that has the line wins).</summary>
    [HarmonyPatch(typeof(LanguageManager), "GetDictionaryString", new System.Type[] { typeof(Dictionary<string, string>), typeof(string) })]
    static class Patch_TowedDecoyUnavailableText
    {
        static void Postfix(string lookupValue, ref string __result)
        {
            if (lookupValue != "TowedDecoyUnavaliable") return;
            if (!string.IsNullOrEmpty(__result) && __result != lookupValue) return;
            float max = 22f, min = -2f;
            try
            {
                Vessel own = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
                if (own != null && own.databaseshipdata != null) { max = own.databaseshipdata.towedDecoyMaxSpeed; min = own.databaseshipdata.towedDecoyMinSpeed; }
            }
            catch (System.Exception) { }
            int hi = Mathf.FloorToInt(max - 3f), lo = Mathf.CeilToInt(min + 3f);
            __result = "Conn, torpedo room: unable, the towed decoy can only be handled between " + Mathf.Max(0, lo) + " and " + hi + " knots";
        }
    }
    /// <summary>The map shows a contact's icon where our solution puts it, but trail dots (recorded only above the map's
    /// qualityToDrawTails, 85%) and noisemaker icons at true positions. A towed decoy is a noisemaker that stays out all
    /// match, so when our solution on its ship slipped, the decoy and the old trail still showed where the ship really was
    /// (Raf, 29 Nov: Collins vs Perry). In a duel, for every other player's vessel: below the tails threshold (or not
    /// detected) its trail is cleared and its towed decoy's icon hidden; above it both come back as the game draws them.</summary>
    public static class MapTruth
    {
        public static void Update()
        {
            SensorManager sm = UIFunctions.globaluifunctions.playerfunctions.sensormanager;
            TacticalMap tm = sm.tacticalmap;
            if (tm == null || tm.mapContact == null || sm.solutionQualityOfContacts == null || sm.detectedByPlayer == null) return;
            foreach (Opponent o in Duel.InGame)
            {
                Vessel v = o.Puppet;
                if (v == null) continue;
                int i = v.vesselListIndex;
                if (i < 0 || i >= tm.mapContact.Length || i >= sm.detectedByPlayer.Length) continue;
                bool truth = sm.detectedByPlayer[i] && sm.solutionQualityOfContacts[i] >= tm.qualityToDrawTails;
                MapContact mc = tm.mapContact[i];
                if (!truth && mc != null && mc.positionMarkerQueue != null && mc.positionMarkerQueue.Count > 0)
                {
                    bool shown = mc.gameObject.activeSelf;
                    tm.ClearMapContactTrail(mc, true); // also resets the move count RecordAllPositions relies on
                    mc.gameObject.SetActive(shown);
                }
                DotModTowedDecoy d = v.vesselmovement != null ? v.vesselmovement.towedDecoy : null;
                if (d == null) continue;
                Noisemaker nm = Traverse.Create(d).Field("noisemaker").GetValue<Noisemaker>();
                if (nm == null || nm.tacMapNoisemakerIcon == null) continue;
                bool want = truth && d.GetDecoyActive();
                GameObject icon = nm.tacMapNoisemakerIcon.gameObject;
                if (icon.activeSelf != want) icon.SetActive(want);
            }
        }
    }}
