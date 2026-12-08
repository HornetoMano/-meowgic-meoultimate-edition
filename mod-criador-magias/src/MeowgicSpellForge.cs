// MeowgicSpellForge - criador de magias in-game para o Meowgic.
//
// Baseado na engenharia reversa: uma magia e um template Fireball em
// ControllerPlayerCharacter.fireballs[] (campo spell = frase de voz, mais
// campos publicos de dano/velocidade/contagem/explosao/tipo/flags e
// componentes de efeito por padrao ja no prefab). HandleMagicWand procura
// LastSpell pelo nome nessa lista e instancia o template como projetil
// (FireFireball -> _FireballServer -> Instantiate(fireballs[id])).
//
// Este mod, com menu na tecla F7:
//   * clona um template existente (a "base"), renomeia e ajusta os campos
//     publicos + tipo/opcionalmente chapeu (FireballActivateHat) em runtime;
//   * anexa o clone NO FIM do fireballs[] do jogador local (reconstruindo o
//     array a partir do snapshot original a cada deteccao de jogador);
//   * atribui uma tecla propria a cada magia criada (capturada no menu) e
//     conjura pela pipeline real (LastSpell + janela em IsMagicButton,
//     com retry de 2,5s como no SoloMagias - exige varinha na mao);
//   * salva as definicoes em config/custom-spells.json (BepInEx) e as
//     recria a cada partida; patenteia a frase no SpellRecognizer.Init
//     (postfix adicionando as palavras a lista `spells` do reconhecedor).
//
// Coop: o clone entra no FIM do array - clientes precisam do mod com a mesma
// lista de definicoes na mesma ordem (indices de FireFireball replicados).

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MeowgicSpellForge
{
    [Serializable]
    public class SpellDef
    {
        public string name = "nova magia";
        public string baseSpell = "fireball";
        public int damage = 10;
        public int stamina = 20;
        public float speed = 18f;
        public int count = 1;
        public float lifetime = 4f;
        public float explosionRadius = 0f;
        public float explosionForce = 0f;
        public float forward = 0f;
        public string typeName = "FIRE";
        public bool explodeOnCollision = false;
        public bool canBurn = false;
        public bool canFrost = false;
        public bool canLevitate = false;
        public bool teleport = false;
        public bool damageOwner = false;
        public string hat = "";
        public int keyCode = 0; // (int)KeyCode; 0 = sem tecla
    }

    [Serializable]
    public class SpellDefList
    {
        public List<SpellDef> spells = new List<SpellDef>();
    }

    [BepInPlugin(PluginGuid, "Meowgic - Criador de Magias", PluginVersion)]
    public class MeowgicSpellForgePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.spellforge";
        public const string PluginVersion = "1.2.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<KeyboardShortcut> KeyMenu;
        internal static string SpellsPath;

        void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o criador de magias.");
            KeyMenu = Config.Bind("Interface", "ToggleMenuKey", new KeyboardShortcut(KeyCode.F7),
                "Tecla que abre/fecha o menu do criador de magias.");
            try { SpellsPath = Path.Combine(Paths.ConfigPath, "custom-spells.json"); } catch { SpellsPath = "custom-spells.json"; }
            SpellForgeRuntime.LoadDefs();

            var harmony = new Harmony(PluginGuid);
            try
            {
                SpellForgePatches.PatchAll(harmony);
                Log.LogInfo("[Forge] patches aplicados (ActiveUpdate, IsMagicButton, SpellRecognizer.Init).");
            }
            catch (Exception ex)
            {
                Log.LogError("[Forge] falha ao aplicar patches: " + ex);
            }
            Log.LogInfo("[Forge] carregado. F7 = criador de magias (" + SpellForgeRuntime.Defs.Count + " magia(s) salva(s)).");
        }
    }

    // --------------------------------------------------------------- patches
    internal static class SpellForgePatches
    {
        public static void PatchAll(Harmony harmony)
        {
            var cpc = SpellForgeRuntime.FindType("ControllerPlayerCharacter");
            var active = cpc != null ? AccessTools.Method(cpc, "ActiveUpdate") : null;
            if (active != null) harmony.Patch(active, postfix: new HarmonyMethod(typeof(SpellForgePatches), nameof(ActiveUpdatePostfix)));

            var magicFx = SpellForgeRuntime.FindType("MagicFX");
            var isMagic = magicFx != null ? AccessTools.Method(magicFx, "IsMagicButton") : null;
            if (isMagic != null) harmony.Patch(isMagic, postfix: new HarmonyMethod(typeof(SpellForgePatches), nameof(IsMagicButtonPostfix)));

            var sr = SpellForgeRuntime.FindType("SpellRecognizer");
            var init = sr != null ? AccessTools.Method(sr, "Init") : null;
            if (init != null) harmony.Patch(init, postfix: new HarmonyMethod(typeof(SpellForgePatches), nameof(RecognizerInitPostfix)));
        }

        static bool _inTick;
        public static void ActiveUpdatePostfix()
        {
            if (_inTick || !MeowgicSpellForgePlugin.Enabled.Value) return;
            _inTick = true;
            try { SpellForgeRuntime.Tick(); }
            catch (Exception ex) { MeowgicSpellForgePlugin.Log.LogWarning("[Forge] tick erro: " + ex.Message); }
            finally { _inTick = false; }
        }

        public static void IsMagicButtonPostfix(bool up, ref bool __result)
        {
            if (!MeowgicSpellForgePlugin.Enabled.Value || up) return;
            if (SpellForgeRuntime.MagicButtonWindowFrame >= Time.frameCount) __result = true;
        }

        public static void RecognizerInitPostfix(object __instance)
        {
            try { SpellForgeRuntime.RegisterVoicePhrases(__instance); } catch { }
        }
    }

    // --------------------------------------------------------------- runtime
    internal static class SpellForgeRuntime
    {
        public static readonly List<SpellDef> Defs = new List<SpellDef>();

        static Type _cpcType, _charBase, _fireballType, _activateHatType;
        static MethodInfo _mActivePlayer, _mFireFireball, _mAddStaminaCpc, _mFindByPlayer;
        static FieldInfo _fFireballs, _fLastSpell, _fCpcStamina, _fUsedSpells, _fPlayerCamera;
        static Type _interactiveType;
        static readonly Dictionary<string, int> _customIndex = new Dictionary<string, int>();
        static Transform _forgeContainer;
        static float _pendingStaminaAtCast, _pendingCastTime;
        static FieldInfo _fSpell, _fStamina, _fDamage, _fSpeed, _fCount, _fLifetime,
            _fExplosionRadius, _fExplosionForce, _fForward, _fType,
            _fExplode, _fCanBurn, _fCanFrost, _fCanLevitate, _fTeleport, _fDamageOwner;
        static FieldInfo _fHatName;
        static bool _cached;

        static object _player;
        static Array _originalFireballs; // snapshot (refs) dos templates originais
        static readonly List<GameObject> _clones = new List<GameObject>();
        static int _lastTickFrame = -1;

        public static int MagicButtonWindowFrame = -1;
        static string _pendingSpell;
        static float _pendingExpiry;

        public static string ToastText = "";
        public static float ToastUntil;
        public static readonly List<string> BaseNames = new List<string>();

        public static Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] ts;
                try { ts = asm.GetTypes(); } catch { continue; }
                foreach (var t in ts) if (t.FullName == name || t.Name == name) return t;
            }
            return null;
        }

        static void Cache()
        {
            if (_cached) return;
            _cached = true;
            _cpcType = FindType("ControllerPlayerCharacter");
            _charBase = FindType("CharacterBase");
            _fireballType = FindType("Fireball");
            _activateHatType = FindType("FireballActivateHat");
            if (_cpcType != null)
            {
                _fFireballs = AccessTools.Field(_cpcType, "fireballs");
                _fLastSpell = AccessTools.Field(_cpcType, "LastSpell");
                _fCpcStamina = AccessTools.Field(_cpcType, "stamina");
                _fUsedSpells = AccessTools.Field(_cpcType, "usedSpells");
                _fPlayerCamera = AccessTools.Field(_cpcType, "playerCamera");
                _mFireFireball = AccessTools.Method(_cpcType, "FireFireball");
                _mAddStaminaCpc = AccessTools.Method(_cpcType, "AddStamina");
            }
            _interactiveType = FindType("InteractiveItemSN");
            if (_interactiveType != null) _mFindByPlayer = AccessTools.Method(_interactiveType, "FindByPlayer");
            if (_charBase != null) _mActivePlayer = AccessTools.Method(_charBase, "ActivePlayer");
            if (_fireballType != null)
            {
                _fSpell = AccessTools.Field(_fireballType, "spell");
                _fStamina = AccessTools.Field(_fireballType, "stamina");
                _fDamage = AccessTools.Field(_fireballType, "damage");
                _fSpeed = AccessTools.Field(_fireballType, "speed");
                _fCount = AccessTools.Field(_fireballType, "count");
                _fLifetime = AccessTools.Field(_fireballType, "lifetime");
                _fExplosionRadius = AccessTools.Field(_fireballType, "explosionRadius");
                _fExplosionForce = AccessTools.Field(_fireballType, "explosionForce");
                _fForward = AccessTools.Field(_fireballType, "forward");
                _fType = AccessTools.Field(_fireballType, "type");
                _fExplode = AccessTools.Field(_fireballType, "explodeOnCollision");
                _fCanBurn = AccessTools.Field(_fireballType, "canBurn");
                _fCanFrost = AccessTools.Field(_fireballType, "canFrost");
                _fCanLevitate = AccessTools.Field(_fireballType, "canLevitate");
                _fTeleport = AccessTools.Field(_fireballType, "teleport");
                _fDamageOwner = AccessTools.Field(_fireballType, "damageOwner");
            }
            if (_activateHatType != null) _fHatName = AccessTools.Field(_activateHatType, "hat");
            MeowgicSpellForgePlugin.Log.LogInfo("[Forge] tipos: CPC=" + (_cpcType != null) +
                " Fireball=" + (_fireballType != null) + " fireballsField=" + (_fFireballs != null) + ".");
        }

        // ---- persistencia -----------------------------------------------------
        public static void LoadDefs()
        {
            try
            {
                string path = MeowgicSpellForgePlugin.SpellsPath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    var list = JsonUtility.FromJson<SpellDefList>(File.ReadAllText(path));
                    if (list != null && list.spells != null)
                    {
                        Defs.Clear();
                        Defs.AddRange(list.spells);
                    }
                }
            }
            catch (Exception ex) { MeowgicSpellForgePlugin.Log.LogWarning("[Forge] falha ao ler custom-spells.json: " + ex.Message); }
        }

        public static void SaveDefs()
        {
            try
            {
                var list = new SpellDefList();
                list.spells.AddRange(Defs);
                File.WriteAllText(MeowgicSpellForgePlugin.SpellsPath, JsonUtility.ToJson(list, true));
            }
            catch (Exception ex) { MeowgicSpellForgePlugin.Log.LogWarning("[Forge] falha ao salvar custom-spells.json: " + ex.Message); }
        }

        public static void ShowToast(string text, float seconds)
        {
            ToastText = text;
            ToastUntil = Time.time + seconds;
        }

        // ---- reconstrucao das magias no jogador --------------------------------
        static string GetStr(FieldInfo f, object inst)
        {
            try { return f != null ? f.GetValue(inst) as string : null; } catch { return null; }
        }

        static object FindBaseTemplate(string spellName)
        {
            if (_originalFireballs == null) return null;
            foreach (var fb in _originalFireballs)
            {
                var t = fb as Component;
                if (t == null) continue;
                string s = GetStr(_fSpell, fb);
                if (string.Equals(s, spellName, StringComparison.OrdinalIgnoreCase)) return fb;
            }
            return null;
        }

        public static void RebuildSpells(object player)
        {
            Cache();
            if (player == null || _fFireballs == null) return;
            foreach (var g in _clones) { try { if (g != null) UnityEngine.Object.Destroy(g); } catch { } }
            _clones.Clear();

            var arr = _fFireballs.GetValue(player) as Array;
            if (arr == null) return;
            if (_originalFireballs == null || ReferenceEquals(_originalFireballs, arr) == false && _originalFireballs.Length != arr.Length)
            {
                // snapshot da primeira vez (templates originais, antes de anexar clones)
                if (_originalFireballs == null) _originalFireballs = (Array)arr.Clone();
            }
            if (_originalFireballs == null) _originalFireballs = (Array)arr.Clone();

            BaseNames.Clear();
            foreach (var fb in _originalFireballs)
            {
                string s = GetStr(_fSpell, fb);
                if (!string.IsNullOrEmpty(s) && !BaseNames.Contains(s)) BaseNames.Add(s);
            }

            var built = new List<object>();
            foreach (var fb in _originalFireballs) built.Add(fb);
            _customIndex.Clear();
            foreach (var def in Defs)
            {
                var cloneFb = BuildClone(def, player);
                if (cloneFb != null)
                {
                    _customIndex[def.name] = built.Count;
                    built.Add(cloneFb);
                }
            }
            var novo = Array.CreateInstance(_fireballType, built.Count);
            for (int i = 0; i < built.Count; i++) novo.SetValue(built[i], i);
            _fFireballs.SetValue(player, novo);
            MeowgicSpellForgePlugin.Log.LogInfo("[Forge] fireballs[] reconstruido: " + _originalFireballs.Length +
                " originais + " + (built.Count - _originalFireballs.Length) + " criadas.");
        }

        static object BuildClone(SpellDef def, object player)
        {
            try
            {
                var baseFb = FindBaseTemplate(def.baseSpell) as Component;
                if (baseFb == null)
                {
                    MeowgicSpellForgePlugin.Log.LogWarning("[Forge] base '" + def.baseSpell + "' nao encontrada p/ '" + def.name + "'.");
                    return null;
                }
                var go = UnityEngine.Object.Instantiate(baseFb.gameObject);
                var pc = player as Component;
                if (pc != null)
                {
                    // Templates originais: activeSelf=true sob pai INATIVO (o jogo
                    // instancia o projetil do template sem reativar - _FireballServer
                    // nao chama SetActive). Espelhar isso: clone ativo sob container
                    // inativo. SetActive(false) no clone faria o projetil nascer inativo.
                    if (_forgeContainer == null)
                    {
                        var cont = new GameObject("SpellForgeTemplates");
                        cont.transform.SetParent(pc.transform, false);
                        cont.SetActive(false);
                        _forgeContainer = cont.transform;
                    }
                    go.transform.SetParent(_forgeContainer, false);
                }
                go.SetActive(true);
                _clones.Add(go);
                var fb = go.GetComponent(_fireballType);
                if (fb == null) { UnityEngine.Object.Destroy(go); _clones.Remove(go); return null; }

                Set(_fSpell, fb, def.name);
                Set(_fStamina, fb, def.stamina);
                Set(_fDamage, fb, def.damage);
                Set(_fSpeed, fb, def.speed);
                Set(_fCount, fb, Mathf.Max(1, def.count));
                Set(_fLifetime, fb, def.lifetime);
                Set(_fExplosionRadius, fb, def.explosionRadius);
                Set(_fExplosionForce, fb, def.explosionForce);
                Set(_fForward, fb, def.forward);
                Set(_fExplode, fb, def.explodeOnCollision);
                Set(_fCanBurn, fb, def.canBurn);
                Set(_fCanFrost, fb, def.canFrost);
                Set(_fCanLevitate, fb, def.canLevitate);
                Set(_fTeleport, fb, def.teleport);
                Set(_fDamageOwner, fb, def.damageOwner);
                try
                {
                    var enumType = _fireballType.GetNestedType("FireballType");
                    if (enumType != null && def.typeName != null)
                        _fType.SetValue(fb, Enum.Parse(enumType, def.typeName));
                }
                catch { }
                if (!string.IsNullOrEmpty(def.hat) && _activateHatType != null && _fHatName != null)
                {
                    var hatComp = go.GetComponent(_activateHatType);
                    if (hatComp == null) hatComp = go.AddComponent(_activateHatType);
                    _fHatName.SetValue(hatComp, def.hat);
                }
                return fb;
            }
            catch (Exception ex)
            {
                MeowgicSpellForgePlugin.Log.LogWarning("[Forge] falha ao clonar '" + def.name + "': " + ex.Message);
                return null;
            }
        }

        static void Set(FieldInfo f, object inst, object value)
        {
            try { f?.SetValue(inst, value); } catch { }
        }

        // ---- voz ----------------------------------------------------------------
        public static void RegisterVoicePhrases(object recognizer)
        {
            try
            {
                var srType = recognizer.GetType();
                var fSpells = AccessTools.Field(srType, "spells");
                var list = fSpells != null ? fSpells.GetValue(recognizer) as System.Collections.IList : null;
                if (list == null) return;
                int added = 0;
                foreach (var def in Defs)
                {
                    string[] words = (def.name ?? "").Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length == 0) continue;
                    bool exists = false;
                    foreach (var e in list)
                    {
                        var w = e as string[];
                        if (w != null && string.Join(" ", w).Equals(string.Join(" ", words), StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    }
                    if (!exists) { list.Add(words); added++; }
                }
                if (added > 0)
                    MeowgicSpellForgePlugin.Log.LogInfo("[Forge] " + added + " frase(s) de voz registradas no reconhecedor.");
            }
            catch { }
        }

        // ---- tick / cast ---------------------------------------------------------
        public static void Tick()
        {
            if (Time.frameCount == _lastTickFrame) return;
            _lastTickFrame = Time.frameCount;
            try { TickInner(); }
            catch (Exception ex) { MeowgicSpellForgePlugin.Log.LogWarning("[Forge] tick erro: " + ex.Message); }
        }

        static void TickInner()
        {
            Cache();
            if (MeowgicSpellForgePlugin.KeyMenu != null && MeowgicSpellForgePlugin.KeyMenu.Value.IsDown())
                SpellForgeHud.ToggleMenu = !SpellForgeHud.ToggleMenu;
            object p = null;
            try { p = _mActivePlayer != null ? _mActivePlayer.Invoke(null, null) : null; } catch { }
            if (!ReferenceEquals(p, _player))
            {
                _player = p;
                _originalFireballs = null;
                if (p != null)
                {
                    AttachHud(p);
                    RebuildSpells(p);
                    MeowgicSpellForgePlugin.Log.LogInfo("[Forge] jogador detectado; magias criadas aplicadas (" + Defs.Count + ").");
                }
            }
            if (_player == null) return;

            SpellForgeHud.CaptureKeyIfNeeded();

            foreach (var def in Defs)
            {
                if (def.keyCode == 0) continue;
                if (Input.GetKeyDown((KeyCode)def.keyCode)) CastCustom(def.name);
            }
            TickPending();
        }

        static float GetStamina()
        {
            try { return _fCpcStamina != null ? (float)_fCpcStamina.GetValue(_player) : 999f; } catch { return 999f; }
        }

        static int FindInArray(string spellName)
        {
            try
            {
                var arr = _fFireballs != null ? _fFireballs.GetValue(_player) as Array : null;
                if (arr == null) return -2;
                for (int i = 0; i < arr.Length; i++)
                {
                    string s = GetStr(_fSpell, arr.GetValue(i));
                    if (string.Equals(s, spellName, StringComparison.OrdinalIgnoreCase)) return i;
                }
                return -1;
            }
            catch { return -2; }
        }

        static bool HasWandSimple()
        {
            try
            {
                if (_interactiveType == null || _mFindByPlayer == null || _player == null) return true;
                int id = (int)_player.GetType().GetMethod("GetNetworkId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(_player, null);
                var placementType = _interactiveType.GetNestedType("Placement");
                object placement = placementType != null ? Enum.ToObject(placementType, 2) : (object)2;
                object item = _mFindByPlayer.Invoke(null, new object[] { id, placement, true });
                return item != null;
            }
            catch { return true; }
        }

        public static void CastCustom(string spellName)
        {
            if (_player == null || _fLastSpell == null || string.IsNullOrEmpty(spellName)) return;
            Cache();
            int foundIdx = FindInArray(spellName);
            _fLastSpell.SetValue(_player, spellName);
            MagicButtonWindowFrame = Time.frameCount + 3;
            _pendingSpell = spellName;
            _pendingStaminaAtCast = GetStamina();
            _pendingCastTime = Time.time;
            _pendingExpiry = Time.time + 2.5f;
            MeowgicSpellForgePlugin.Log.LogInfo("[Forge] conjurar '" + spellName + "': indice no array=" +
                (foundIdx >= 0 ? foundIdx.ToString() : "NAO ENCONTRADO") + " stamina=" + _pendingStaminaAtCast.ToString("0") +
                " varinha=" + HasWandSimple() + ".");
        }

        // Disparo direto (mesmo caminho dos bots): FireFireball(owner, idx, pos, dir)
        // + custo de stamina + registro em usedSpells. Fallback quando o
        // HandleMagicWand nao consome a LastSpell (loop sem match / sem varinha).
        static bool DirectFire(string spellName)
        {
            try
            {
                Cache();
                int idx;
                if (!_customIndex.TryGetValue(spellName, out idx) || _mFireFireball == null)
                {
                    MeowgicSpellForgePlugin.Log.LogWarning("[Forge] fallback: '" + spellName + "' nao esta no indice de criadas.");
                    return false;
                }
                var def = Defs.Find(d => string.Equals(d.name, spellName, StringComparison.OrdinalIgnoreCase));
                int cost = def != null ? def.stamina : 0;
                float st = GetStamina();
                if (cost > 0 && st < cost)
                {
                    ShowToast("Stamina insuficiente p/ '" + spellName + "' (" + st.ToString("0") + " < " + cost + ")", 4f);
                    MeowgicSpellForgePlugin.Log.LogWarning("[Forge] fallback abortado: stamina " + st.ToString("0") + " < custo " + cost + ".");
                    return false;
                }
                var pc = (Component)_player;
                int owner = 0;
                try { owner = (int)_player.GetType().GetMethod("GetNetworkId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(_player, null); } catch { }
                Vector3 dir = pc.transform.forward;
                try
                {
                    var cam = _fPlayerCamera != null ? _fPlayerCamera.GetValue(_player) as Component : null;
                    if (cam != null) dir = cam.transform.forward;
                }
                catch { }
                Vector3 spawnPos = pc.transform.position + Vector3.up * 1.2f + dir * 0.5f;
                _mFireFireball.Invoke(_player, new object[] { owner, idx, spawnPos, dir });
                if (cost > 0) { try { _mAddStaminaCpc?.Invoke(_player, new object[] { -cost }); } catch { } }
                try
                {
                    var used = _fUsedSpells != null ? _fUsedSpells.GetValue(_player) as System.Collections.IList : null;
                    string up = spellName.ToUpperInvariant();
                    bool has = false;
                    if (used != null) { foreach (var u in used) if (string.Equals(u as string, up, StringComparison.OrdinalIgnoreCase)) { has = true; break; } }
                    if (used != null && !has) used.Add(up);
                }
                catch { }
                MeowgicSpellForgePlugin.Log.LogInfo("[Forge] disparo direto (fallback): '" + spellName + "' idx=" + idx + " custo=" + cost + ".");
                return true;
            }
            catch (Exception ex)
            {
                MeowgicSpellForgePlugin.Log.LogWarning("[Forge] fallback falhou: " + ex.Message);
                return false;
            }
        }

        static void AttachHud(object player)
        {
            try
            {
                var comp = (Component)player;
                if (comp.GetComponent<SpellForgeHud>() == null)
                    comp.gameObject.AddComponent<SpellForgeHud>();
            }
            catch (Exception ex) { MeowgicSpellForgePlugin.Log.LogWarning("[Forge] falha ao anexar HUD: " + ex.Message); }
        }

        static void TickPending()
        {
            if (_pendingSpell == null || _player == null || _fLastSpell == null) return;
            float stNow = GetStamina();
            bool staminaSpent = stNow < _pendingStaminaAtCast - 0.01f;
            if (staminaSpent) { _pendingSpell = null; return; } // o jogo conjurou (descontou no disparo animado)

            string cur = null;
            try { cur = _fLastSpell.GetValue(_player) as string; } catch { }
            bool stillOurs = string.Equals(cur, _pendingSpell, StringComparison.OrdinalIgnoreCase);

            if (Time.time - _pendingCastTime >= 1.2f)
            {
                // 1,2s sem desconto de stamina: ou o loop nao casou o nome, ou o
                // jogo limpou por falta de varinha, ou o disparo animado nao saiu.
                string name = _pendingSpell;
                _pendingSpell = null;
                if (!DirectFire(name))
                    ShowToast("Magia '" + name + "' nao saiu (ver log [Forge]).", 4f);
                return;
            }
            if (Time.time > _pendingExpiry) { _pendingSpell = null; return; }
            // So reafirma enquanto eh nossa: se o jogo ja consumiu/limpou, reafirmar
            // casaria o loop de novo todo frame (rajada) - esperar o desconto.
            if (stillOurs)
            {
                _fLastSpell.SetValue(_player, _pendingSpell);
                MagicButtonWindowFrame = Time.frameCount + 3;
            }
        }

        // ---- API do menu -----------------------------------------------------------
        public static bool NameTaken(string name)
        {
            if (string.Equals(name, "", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var b in BaseNames) if (string.Equals(b, name, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var d in Defs) if (string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool AddDef(SpellDef def)
        {
            if (NameTaken(def.name)) return false;
            Defs.Add(def);
            SaveDefs();
            if (_player != null) RebuildSpells(_player);
            return true;
        }

        public static void RemoveDef(SpellDef def)
        {
            Defs.Remove(def);
            SaveDefs();
            if (_player != null) RebuildSpells(_player);
        }
    }

    // --------------------------------------------------------------- HUD/menu
    public class SpellForgeHud : MonoBehaviour
    {
        public static bool ToggleMenu;
        static Rect _menuRect = new Rect(130, 90, 460, 600);
        static Vector2 _scroll;
        static bool _capturing;

        // estado do formulario de criacao
        static string _nameText = "triple fireball";
        static int _baseIdx;
        static int _damage = 8, _stamina = 30, _count = 3;
        static float _speed = 18f, _lifetime = 4f, _explRadius = 2f, _explForce = 10f, _forward = 0f;
        static int _typeIdx;
        static readonly string[] TypeNames = { "FIRE", "AIR", "ICE", "WATER", "NONE" };
        static bool _explode, _burn, _frost, _levitate, _teleport, _dmgOwner;
        static string _hatText = "";
        static int _keyCode;

        void OnGUI()
        {
            // anexado ao jogador (mesmo padrao dos outros mods, via Tick nao; ver abaixo)
            if (!MeowgicSpellForgePlugin.Enabled.Value) return;
            int oldLabel = GUI.skin.label.fontSize;
            int oldButton = GUI.skin.button.fontSize;
            int oldToggle = GUI.skin.toggle.fontSize;
            int oldWindow = GUI.skin.window.fontSize;
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.019f), 14, 22);
            GUI.skin.label.fontSize = fs;
            GUI.skin.button.fontSize = fs;
            GUI.skin.toggle.fontSize = fs;
            GUI.skin.window.fontSize = fs + 1;
            try
            {
                string t = SpellForgeRuntime.ToastText;
                if (!string.IsNullOrEmpty(t) && Time.time <= SpellForgeRuntime.ToastUntil)
                {
                    var r = new Rect(Screen.width / 2f - 320, Screen.height - 110, 640, 34);
                    GUI.Box(r, t);
                }
                if (ToggleMenu) DrawMenu();
            }
            finally
            {
                GUI.skin.label.fontSize = oldLabel;
                GUI.skin.button.fontSize = oldButton;
                GUI.skin.toggle.fontSize = oldToggle;
                GUI.skin.window.fontSize = oldWindow;
            }
        }

        public static void CaptureKeyIfNeeded()
        {
            if (!_capturing) return;
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
            {
                if (k == KeyCode.None || k == KeyCode.F7) continue;
                if (Input.GetKeyDown(k))
                {
                    if (k == KeyCode.Escape) { _capturing = false; return; }
                    _keyCode = (int)k;
                    _capturing = false;
                    SpellForgeRuntime.ShowToast("Tecla definida: " + k, 3f);
                    return;
                }
            }
        }

        void DrawMenu()
        {
            float w = Mathf.Clamp(Screen.width * 0.36f, 420f, 520f);
            float h = Mathf.Clamp(Screen.height * 0.86f, 540f, Screen.height - 24f);
            _menuRect.width = w; _menuRect.height = h;
            _menuRect.x = Mathf.Clamp(_menuRect.x, 8, Mathf.Max(8, Screen.width - w - 8));
            _menuRect.y = Mathf.Clamp(_menuRect.y, 8, Mathf.Max(8, Screen.height - h - 8));
            _menuRect = GUI.Window(995, _menuRect, DrawContent, "Criador de Magias (F7)");
        }

        void DrawContent(int id)
        {
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("-- Magias criadas --");
            if (SpellForgeRuntime.Defs.Count == 0) GUILayout.Label("(nenhuma ainda)");
            SpellDef remove = null;
            foreach (var def in SpellForgeRuntime.Defs)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(def.name + "  [base " + def.baseSpell + ", dano " + def.damage + ", " +
                    (def.keyCode != 0 ? ((KeyCode)def.keyCode).ToString() : "sem tecla") + "]");
                if (GUILayout.Button("Usar", GUILayout.Width(62), GUILayout.Height(26))) SpellForgeRuntime.CastCustom(def.name);
                if (GUILayout.Button("Remover", GUILayout.Width(82), GUILayout.Height(26))) remove = def;
                GUILayout.EndHorizontal();
            }
            if (remove != null) SpellForgeRuntime.RemoveDef(remove);

            GUILayout.Space(10);
            GUILayout.Label("-- Nova magia --");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Nome (frase de voz):", GUILayout.Width(150));
            _nameText = GUILayout.TextField(_nameText ?? "", GUILayout.Height(28));
            GUILayout.EndHorizontal();

            if (SpellForgeRuntime.BaseNames.Count > 0)
            {
                _baseIdx = Mathf.Clamp(_baseIdx, 0, SpellForgeRuntime.BaseNames.Count - 1);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Base (template):", GUILayout.Width(150));
                if (GUILayout.Button("<", GUILayout.Width(36), GUILayout.Height(28)))
                    _baseIdx = (_baseIdx - 1 + SpellForgeRuntime.BaseNames.Count) % SpellForgeRuntime.BaseNames.Count;
                GUILayout.Label(SpellForgeRuntime.BaseNames[_baseIdx]);
                if (GUILayout.Button(">", GUILayout.Width(36), GUILayout.Height(28)))
                    _baseIdx = (_baseIdx + 1) % SpellForgeRuntime.BaseNames.Count;
                GUILayout.EndHorizontal();
            }
            else GUILayout.Label("Base: (entre numa partida p/ listar os templates)");

            _damage = SliderInt("Dano", _damage, 0, 100);
            _stamina = SliderInt("Custo stamina", _stamina, 0, 100);
            _count = SliderInt("Projeteis", _count, 1, 8);
            _speed = SliderFloat("Velocidade", _speed, 4f, 60f);
            _lifetime = SliderFloat("Vida (s)", _lifetime, 0.5f, 10f);
            _explRadius = SliderFloat("Raio explosao", _explRadius, 0f, 12f);
            _explForce = SliderFloat("Forca explosao", _explForce, 0f, 60f);
            _forward = SliderFloat("Impulso (forward)", _forward, 0f, 20f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Tipo: " + TypeNames[_typeIdx], GUILayout.Width(150));
            if (GUILayout.Button("trocar", GUILayout.Height(28)))
                _typeIdx = (_typeIdx + 1) % TypeNames.Length;
            GUILayout.EndHorizontal();
            _explode = GUILayout.Toggle(_explode, " Explode ao colidir");
            _burn = GUILayout.Toggle(_burn, " Queima (canBurn)");
            _frost = GUILayout.Toggle(_frost, " Congela (canFrost)");
            _levitate = GUILayout.Toggle(_levitate, " Levita (canLevitate)");
            _teleport = GUILayout.Toggle(_teleport, " Teleporta (teleport)");
            _dmgOwner = GUILayout.Toggle(_dmgOwner, " Dano no dono");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Chapeu (vazio = nenhum):", GUILayout.Width(190));
            _hatText = GUILayout.TextField(_hatText ?? "", GUILayout.Height(28));
            GUILayout.EndHorizontal();
            GUILayout.Label("ex.: viking, miner, tophat, crown, santa, cowboy, sombrero");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Tecla: " + (_keyCode != 0 ? ((KeyCode)_keyCode).ToString() : "(nenhuma)"), GUILayout.Width(190));
            if (GUILayout.Button(_capturing ? "pressione uma tecla..." : "Capturar tecla", GUILayout.Height(28)))
                _capturing = !_capturing;
            if (GUILayout.Button("limpar", GUILayout.Height(28))) _keyCode = 0;
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            if (GUILayout.Button("CRIAR MAGIA", GUILayout.Height(36)))
            {
                string nm = (_nameText ?? "").Trim().ToLowerInvariant();
                if (SpellForgeRuntime.BaseNames.Count == 0)
                    SpellForgeRuntime.ShowToast("Entre numa partida primeiro (base vem dos templates do jogador).", 4f);
                else if (string.IsNullOrEmpty(nm) || SpellForgeRuntime.NameTaken(nm))
                    SpellForgeRuntime.ShowToast("Nome invalido ou ja existe.", 4f);
                else
                {
                    var def = new SpellDef
                    {
                        name = nm,
                        baseSpell = SpellForgeRuntime.BaseNames[_baseIdx],
                        damage = _damage,
                        stamina = _stamina,
                        count = _count,
                        speed = _speed,
                        lifetime = _lifetime,
                        explosionRadius = _explRadius,
                        explosionForce = _explForce,
                        forward = _forward,
                        typeName = TypeNames[_typeIdx],
                        explodeOnCollision = _explode,
                        canBurn = _burn,
                        canFrost = _frost,
                        canLevitate = _levitate,
                        teleport = _teleport,
                        damageOwner = _dmgOwner,
                        hat = (_hatText ?? "").Trim(),
                        keyCode = _keyCode
                    };
                    if (SpellForgeRuntime.AddDef(def))
                    {
                        SpellForgeRuntime.ShowToast("Magia '" + nm + "' criada!", 4f);
                        MeowgicSpellForgePlugin.Log.LogInfo("[Forge] magia criada: '" + nm + "' (base " + def.baseSpell + ").");
                    }
                    else SpellForgeRuntime.ShowToast("Nome invalido ou ja existe.", 4f);
                }
            }
            GUILayout.Label("Precisa da varinha na mao p/ conjurar (pipeline do jogo). A frase de voz e registrada se o reconhecedor inicializar depois da criacao.");
            GUILayout.Space(4);
            if (GUILayout.Button("Fechar (F7)", GUILayout.Height(30))) ToggleMenu = false;
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        static int SliderInt(string label, int v, int min, int max)
        {
            GUILayout.Label(label + ": " + v);
            float f = GUILayout.HorizontalSlider(v, min, max, GUILayout.Height(24));
            return Mathf.RoundToInt(f);
        }

        static float SliderFloat(string label, float v, float min, float max)
        {
            GUILayout.Label(label + ": " + v.ToString("0.0"));
            return GUILayout.HorizontalSlider(v, min, max, GUILayout.Height(24));
        }
    }
}
