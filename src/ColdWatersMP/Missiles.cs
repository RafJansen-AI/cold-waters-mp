// Cold Waters MP - anti-ship missiles: chaff. C# 5 / .NET 3.5.
// A missile's guidance runs in the firer's game; the defender's game holds a copy that follows the firer's states.
// The defender decides, as for torpedo hits: shoot-downs by guns or SAMs (Weapons, G_TORP_DOWN) and chaff (here).
// Player_AntiMissileGuns.DeployChaff(incomingMissile) throws a chaff cloud and rolls the ship's chaff chance against that
// missile; on success the missile is pointed at the chaff. The defender sends where the cloud is and whether it worked;
// every game shows the cloud, and the firer points its real missile at it.
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    public static class Missiles
    {
        public const byte G_CHAFF = 24;

        static bool _inChaff;
        static GameObject _chaffObj;

        public static void BeforeDeployChaff() { _inChaff = Duel.InDuel; _chaffObj = null; }

        /// <summary>CreatePooled postfix: the first object made inside DeployChaff is the chaff cloud.</summary>
        public static void OnCreated(GameObject go) { if (_inChaff && _chaffObj == null) _chaffObj = go; }

        public static void AfterDeployChaff(Player_AntiMissileGuns amg, Torpedo incoming)
        {
            bool was = _inChaff; _inChaff = false;
            if (!was || _chaffObj == null || Duel.Session == null) return;
            try
            {
                int cm = amg.parentVessel != null ? amg.parentVessel.databaseshipdata.chaffID : -1;
                if (cm < 0) return;
                Vector3 pos = _chaffObj.transform.position; Vector3 eul = _chaffObj.transform.eulerAngles;
                int firer, id;
                bool copy = Weapons.CopyOf(incoming, out firer, out id);
                bool fooled = copy && incoming.chaffed;
                Duel.Session.SendGame(G_CHAFF, w =>
                {
                    w.Write(cm); w.Write(pos.x); w.Write(pos.y); w.Write(pos.z); w.Write(eul.x); w.Write(eul.y); w.Write(eul.z);
                    w.Write(firer); w.Write(id); w.Write(fooled);
                }, true);
                Duel.Log("~Chaff launched" + (copy ? " against missile #" + id + " of player " + firer + (fooled ? ": it went for the chaff" : ": not fooled") : ""));
            }
            catch (System.Exception ex) { Duel.Log("~Chaff send failed: " + ex.Message); }
        }

        public static bool OnMessage(byte type, BinaryReader r)
        {
            if (type != G_CHAFF) return false;
            int cm = r.ReadInt32();
            Vector3 pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            Vector3 eul = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            int firer = r.ReadInt32(); int id = r.ReadInt32(); bool fooled = r.ReadBoolean();
            if (!Duel.InDuel || Duel.Session == null || Duel.Session.LastSender == Duel.Session.MyId) return true;
            try
            {
                DatabaseCountermeasureData[] cms = UIFunctions.globaluifunctions.database.databasecountermeasuredata;
                if (cm < 0 || cm >= cms.Length || cms[cm] == null || cms[cm].countermeasureObject == null) return true;
                // As the AI's DeployChaff: a pooled chaff cloud with its countermeasure data (no noisemaker list).
                GameObject go = ObjectPoolManager.CreatePooled(cms[cm].countermeasureObject, pos, Quaternion.Euler(eul));
                go.SetActive(true);
                Noisemaker n = go.GetComponent<Noisemaker>();
                if (n != null) n.databasecountermeasuredata = cms[cm];
                if (firer == Duel.Session.MyId && fooled)
                {
                    Torpedo t = Weapons.Own(id);
                    if (t != null && !t.shotDown) { t.chaffed = true; t.targetTransform = go.transform; }
                    Duel.Log("Our missile #" + id + " was decoyed by chaff");
                }
                else Duel.Log("~Opponent chaff launched");
            }
            catch (System.Exception ex) { Duel.Log("~Chaff copy failed: " + ex.Message); }
            return true;
        }
    }

    /// <summary>CIWS fire shown to the other players. The defender's own CIWS (Player_AntiMissileGuns) decides; each
    /// burst is sent as (gun, aim point) about 4 times a second, and a stop when the gun ceases. In the other games the
    /// defender's puppet (an AI ship) shows it with its own AI gun mounts (Enemy_AntiMissileGuns.FireGun / StopGun:
    /// turret, barrels, tracers, sound), whose AI stays off: the puppet's AI CIWS would otherwise wake up on its own
    /// (OnTriggerEnter enables it) and shoot down or chaff the firer's real missile in the firer's game.</summary>
    public static class Ciws
    {
        public const byte G_CIWS = 30;
        const float SendEvery = 0.25f, HoldSeconds = 0.6f;

        static readonly float[] _lastSent = new float[16];

        public static void OnOwnFire(int gun, Vector3 aim)
        {
            if (!Duel.InDuel || Duel.Session == null || gun < 0 || gun >= _lastSent.Length) return;
            if (Time.time - _lastSent[gun] < SendEvery) return;
            _lastSent[gun] = Time.time;
            Duel.Session.SendGame(G_CIWS, w => { w.Write((byte)gun); w.Write(true); w.Write(aim.x); w.Write(aim.y); w.Write(aim.z); }, false);
        }

        public static void OnOwnStop(int gun)
        {
            if (!Duel.InDuel || Duel.Session == null || gun < 0 || gun >= _lastSent.Length) return;
            _lastSent[gun] = 0f;
            Duel.Session.SendGame(G_CIWS, w => { w.Write((byte)gun); w.Write(false); w.Write(0f); w.Write(0f); w.Write(0f); }, true);
        }

        class Burst { public Enemy_AntiMissileGuns Amg; public int Gun; public Vector3 Aim; public float Last; }
        static readonly Dictionary<long, Burst> _bursts = new Dictionary<long, Burst>();
        static readonly HashSet<int> _noGunsLogged = new HashSet<int>();
        static System.Reflection.MethodInfo _fire, _stop;

        public static void Reset() { _bursts.Clear(); _noGunsLogged.Clear(); for (int i = 0; i < _lastSent.Length; i++) _lastSent[i] = 0f; }

        public static bool OnMessage(byte type, BinaryReader r)
        {
            if (type != G_CIWS) return false;
            int gun = r.ReadByte(); bool firing = r.ReadBoolean();
            Vector3 aim = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (!Duel.InDuel || Duel.Session == null) return true;
            int from = Duel.Session.LastSender;
            if (from == Duel.Session.MyId) return true;
            Opponent o = Duel.InGameById(from);
            if (o == null || o.Puppet == null) return true;
            try
            {
                Enemy_AntiMissileGuns amg = o.Puppet.GetComponentInChildren<Enemy_AntiMissileGuns>(true);
                if (amg == null || amg.turrets == null || amg.turrets.Length == 0 || amg.tracers == null)
                {
                    if (_noGunsLogged.Add(from)) Duel.Log("~" + o.Label + " fires CIWS, but their puppet (" + o.Puppet.databaseshipdata.shipPrefabName + ") has no CIWS mounts to show it");
                    return true;
                }
                int j = gun % amg.turrets.Length;
                long key = ((long)from << 8) | (uint)j;
                Burst b;
                if (firing)
                {
                    if (!_bursts.TryGetValue(key, out b)) { b = new Burst { Amg = amg, Gun = j }; _bursts[key] = b; Duel.Log("~" + o.Label + "'s CIWS gun " + gun + " firing"); }
                    b.Aim = aim; b.Last = Time.time;
                }
                else if (_bursts.TryGetValue(key, out b)) { _bursts.Remove(key); Stop(b); }
            }
            catch (System.Exception ex) { Duel.Log("~CIWS copy failed: " + ex.Message); }
            return true;
        }

        public static void Update()
        {
            if (_bursts.Count == 0) return;
            List<long> done = null;
            foreach (KeyValuePair<long, Burst> kv in _bursts)
            {
                Burst b = kv.Value;
                if (b.Amg == null || Time.time - b.Last > HoldSeconds) { if (done == null) done = new List<long>(); done.Add(kv.Key); continue; }
                try
                {
                    if (_fire == null) _fire = AccessTools.Method(typeof(Enemy_AntiMissileGuns), "FireGun");
                    _fire.Invoke(b.Amg, new object[] { b.Gun, b.Aim }); // aims turret and barrels, starts tracers and sound
                }
                catch (System.Exception ex) { Duel.Log("~CIWS show failed: " + ex.Message); if (done == null) done = new List<long>(); done.Add(kv.Key); }
            }
            if (done != null) foreach (long k in done) { Burst b; if (_bursts.TryGetValue(k, out b)) { _bursts.Remove(k); Stop(b); } }
        }

        static void Stop(Burst b)
        {
            if (b.Amg == null) return;
            try
            {
                if (_stop == null) _stop = AccessTools.Method(typeof(Enemy_AntiMissileGuns), "StopGun");
                _stop.Invoke(b.Amg, new object[] { b.Gun });
            }
            catch (System.Exception ex) { Duel.Log("~CIWS stop failed: " + ex.Message); }
        }

        public static bool IsPuppetGuns(Vessel v) { return Duel.InDuel && v != null && Duel.IsPuppet(v); }
    }

    [HarmonyPatch(typeof(Player_AntiMissileGuns), "FireGun")]
    static class Patch_PlayerCiws_Fire
    {
        static void Postfix(int i, Vector3 targetPosition) { try { Ciws.OnOwnFire(i, targetPosition); } catch (System.Exception) { } }
    }

    [HarmonyPatch(typeof(Player_AntiMissileGuns), "StopGun")]
    static class Patch_PlayerCiws_Stop
    {
        static void Prefix(Player_AntiMissileGuns __instance, int i, out bool __state)
        {
            __state = false;
            try { __state = __instance.tracers != null && i >= 0 && i < __instance.tracers.Length && __instance.tracers[i] != null && __instance.tracers[i].isPlaying; }
            catch (System.Exception) { }
        }
        static void Postfix(int i, bool __state) { if (__state) { try { Ciws.OnOwnStop(i); } catch (System.Exception) { } } }
    }

    /// <summary>The puppet's AI CIWS never engages on its own: the defender's game decides (see Ciws).</summary>
    [HarmonyPatch(typeof(Enemy_AntiMissileGuns), "OnTriggerEnter")]
    static class Patch_PuppetCiws_Trigger
    {
        static bool Prefix(Enemy_AntiMissileGuns __instance) { return !Ciws.IsPuppetGuns(__instance.parentVessel); }
    }

    [HarmonyPatch(typeof(Enemy_AntiMissileGuns), "FixedUpdate")]
    static class Patch_PuppetCiws_FixedUpdate
    {
        static bool Prefix(Enemy_AntiMissileGuns __instance) { return !Ciws.IsPuppetGuns(__instance.parentVessel); }
    }

    [HarmonyPatch(typeof(Player_AntiMissileGuns), "DeployChaff")]
    static class Patch_PlayerDeployChaff
    {
        static void Prefix() { Missiles.BeforeDeployChaff(); }
        static void Postfix(Player_AntiMissileGuns __instance, Torpedo incomingMissile) { Missiles.AfterDeployChaff(__instance, incomingMissile); }
    }

    [HarmonyPatch(typeof(ObjectPoolManager), "CreatePooled")]
    static class Patch_CreatePooled_Chaff
    {
        static void Postfix(GameObject __result) { if (__result != null) Missiles.OnCreated(__result); }
    }
}
