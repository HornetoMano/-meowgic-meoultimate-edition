// MeowgicSoloMagias - mod BepInEx para o Meowgic (Steam AppID 4252290).
//
// PROBLEMA (engenharia reversa de Assembly-CSharp.dll):
//   As magias de fantasia (Fireball, Tornado, Fly, Push, Sky Strike etc.) sao
//   disfaradas por VOZ: microfone -> DissonanceVoskSubscriber (via
//   DissonanceComms/rede) -> VoskSpeechToText -> SpellRecognizer.LastSpell ->
//   ControllerPlayerCharacter.HandleMagicWand (exige varinha equipada,
//   CanControl, botao magico se PushToSpell, stamina).
//   No player solo essa cadeia quebra em 3 pontos:
//     1) SpellRecognizer.Update() retorna cedo se !GameLogic.Ready() - e
//        Ready() exige NetworkManager rodando servidor/conectado. Solo
//        offline/tutorial nunca inicializa o reconhecedor.
//     2) O audio do microfone so chega ao Vosk se o DissonanceComms estiver
//        ativo (rede de voz). Sem servidor/sessao, nenhum frame e entregue.
//     3) Sem microfone (ou contexto silencioso) nao ha como conjurar.
//
// SOLUCAO deste mod (3 frentes, tudo configuravel):
//   A) Patch em GameLogic.Ready(): em sessao solo (<=1 jogador) retorna true,
//      liberando SpellRecognizer.Init().
//   B) Feed direto de microfone: captura UnityEngine.Microphone (16 kHz) e
//      entrega os frames int16 no mesmo delegate que o jogo usa
//      (DissonanceVoskSubscriber.OnVoskFrameCaptured -> Vosk), SEM passar
//      pela rede do Dissonance. So atua se o Dissonance nao estiver
//      subscrito (para nao duplicar audio em co-op).
//   C) Conjuraçao por teclas: 1-9/0 lancam as magias de fireballs[] do
//      jogador (na ordem do prefab) e F1-F6 as utilitarias (fly, stop,
//      push, spark, wand surprise me, meow). O mod grava o nome em
//      ControllerPlayerCharacter.LastSpell e abre uma janela curta em
//      MagicFX.IsMagicButton - ou seja, a magia passa pela MESMA pipeline
//      do jogo (stamina, FX da varinha, NetworkExecute, FireFireball...).
//      Magias de Supporter Pack (DLC) sao respeitadas/fora da lista.
//
// Nada e enviado a servidor alem do que o proprio jogo ja sincronizaria;
// em co-op o comportamento vanilla permanece (feed direto desliga sozinho).

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MeowgicSoloMagias
{
    [BepInPlugin(PluginGuid, "Meowgic - Magias de Fantasia no Player Solo", PluginVersion)]
    public class MeowgicSoloMagiasPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.solomagias";
        public const string PluginVersion = "1.7.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<bool> CfgForceReadySolo;
        internal static ConfigEntry<bool> CfgDirectMic;
        internal static ConfigEntry<bool> CfgHotkeyCasting;
        internal static ConfigEntry<bool> CfgFreeSpells;
        internal static ConfigEntry<float> CfgMicAmplify;
        internal static ConfigEntry<int> CfgMicDeviceIndex;
        internal static ConfigEntry<bool> CfgMicAgcEnabled;
        internal static ConfigEntry<float> CfgMicHighPassHz;
        internal static ConfigEntry<float> CfgMicNoiseGate;
        internal static ConfigEntry<bool> CfgSelfCastCosmetic;
        internal static ConfigEntry<bool> CfgRegenEnabled;
        internal static ConfigEntry<float> CfgRegenPercent;
        internal static ConfigEntry<float> CfgRegenDelay;
        internal static ConfigEntry<bool> CfgNoFriendlyFire;
        internal static ConfigEntry<KeyboardShortcut>[] SlotKeys;      // slots de magia (sem padrao: teclado numerico 1-9,0 removido)
        internal static ConfigEntry<KeyboardShortcut> KeyFly, KeyStop, KeyPush, KeySpark, KeyWandSurprise, KeyMeow;
        internal static ConfigEntry<KeyboardShortcut> KeySelfMiner, KeySelfFormal, KeySelfSombrero;
        internal static ConfigEntry<KeyboardShortcut> KeySelfRoyal, KeySelfChristmas, KeySelfCowboy, KeySelfViking;
        internal static ConfigEntry<bool> CfgReviveBotsToo;

        void Awake()
        {
            Log = Logger;
            CfgEnabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o mod inteiro.");
            CfgForceReadySolo = Config.Bind("Solo/Voz", "ForceReadyInSolo", true,
                "Libera GameLogic.Ready() em sessao <=1 jogador, para o reconhecedor de voz inicializar no solo.");
            CfgDirectMic = Config.Bind("Solo/Voz", "DirectMicFeed", true,
                "Alimenta o Vosk direto do microfone (16kHz), sem depender do Dissonance/rede. Desliga sozinho se o Dissonance estiver subscrito.");
            CfgMicAmplify = Config.Bind("Solo/Voz", "MicAmplify", 1.0f,
                "Ganho base do microfone no feed direto (ponto de partida do AGC; com AGC ligado o ganho se ajusta sozinho p/ RMS ~0.09).");
            CfgMicDeviceIndex = Config.Bind("Solo/Voz", "MicDeviceIndex", 0,
                "Indice do microfone em Microphone.devices (0 = primeiro). O log mostra nome/taxa do dispositivo em uso; trocar reinicia o feed sozinho.");
            CfgMicAgcEnabled = Config.Bind("Solo/Voz", "MicAgcEnabled", true,
                "AGC: ajusta o ganho automaticamente (alvo RMS ~0.09) conforme o volume da sua voz.");
            CfgMicHighPassHz = Config.Bind("Solo/Voz", "MicHighPassHz", 90f,
                "Corte passa-altas (Hz) no feed direto: remove ronco/manuseio. 0 = desligado.");
            CfgMicNoiseGate = Config.Bind("Solo/Voz", "MicNoiseGate", 0.004f,
                "RMS de entrada abaixo disso vira silencio no feed (0 = desligado).");
            CfgHotkeyCasting = Config.Bind("Solo/Teclas", "HotkeyCasting", true,
                "Lanca magias por teclas (slots sem tecla por padrao - teclado numerico 1-9,0 removido; F1-F6 = utilitarias; KP7-KP9/KP0/KPEnter/KP. = auto-magias do numpad), sem precisar de microfone.");
            CfgFreeSpells = Config.Bind("Solo/Teclas", "FreeSpells", false,
                "true = ignora custo de stamina ao conjurar pelas teclas. false = custo normal do jogo.");
            CfgSelfCastCosmetic = Config.Bind("Solo/AutoMagia", "SelfCastCosmeticHats", true,
                "Magias cosmeticas de chapeu (minerador/dig the tunnel, traje formal/dress for tea, sombreiro/dance with the cactus) aplicadas em VOCE ao conjurar (voz ou tecla). KP7/KP8/KP9/KP0/KPEnter/KP. aplicam direto.");
            CfgRegenEnabled = Config.Bind("Solo/Vida", "HealthRegenEnabled", true,
                "Regenera vida apos um tempo sem tomar dano (padrao 1%/s = 1 HP/s apos 4s sem dano).");
            CfgRegenPercent = Config.Bind("Solo/Vida", "HealthRegenPercentPerSecond", 1f,
                "Porcentagem da vida maxima regenerada por segundo (apos o delay). Vida maxima: 100 -> 1%/s = 1 HP/s.");
            CfgRegenDelay = Config.Bind("Solo/Vida", "HealthRegenDelaySeconds", 4f,
                "Segundos sem tomar dano antes do regen voltar a curar.");
            CfgNoFriendlyFire = Config.Bind("Solo/Dano", "NoFriendlyFire", true,
                "true = magias de jogadores (voce e bots) nao causam dano/queimadura em jogadores. Dano de monstros e do ambiente continua normal. Chapeus cosmeticos continuam aplicando.");

            // Teclado numerico principal (1-9,0) REMOVIDO por padrao: os slots
            // nascem sem tecla. Quem tinha 1-9,0 salvo no .cfg e migrado para
            // None abaixo (da para religar qualquer tecla editando o .cfg).
            SlotKeys = new ConfigEntry<KeyboardShortcut>[10];
            for (int i = 0; i < 10; i++)
            {
                string cfgName = i < 9 ? "Magia" + (i + 1) : "Magia0";
                SlotKeys[i] = Config.Bind("Teclas/Magias", cfgName,
                    new KeyboardShortcut(KeyCode.None), "Slot " + i + " (sem tecla por padrao - teclado numerico removido). Edite o .cfg para religar uma tecla.");
            }
            MigrateNumericRowKeys();
            KeyFly = Config.Bind("Teclas/Utilidade", "Fly", new KeyboardShortcut(KeyCode.F1), "Conjura 'fly' (levitar/controlar objeto).");
            KeyStop = Config.Bind("Teclas/Utilidade", "Stop", new KeyboardShortcut(KeyCode.F2), "Conjura 'stop' (soltar/parar voo).");
            KeyPush = Config.Bind("Teclas/Utilidade", "Push", new KeyboardShortcut(KeyCode.F3), "Conjura 'push' (empurrar objeto segurado).");
            KeySpark = Config.Bind("Teclas/Utilidade", "Spark", new KeyboardShortcut(KeyCode.F4), "Conjura 'spark' (liga/desliga lanterna).");
            KeyWandSurprise = Config.Bind("Teclas/Utilidade", "WandSurpriseMe", new KeyboardShortcut(KeyCode.F5), "Conjura 'wand surprise me' (troca visual da varinha).");
            KeyMeow = Config.Bind("Teclas/Utilidade", "Meow", new KeyboardShortcut(KeyCode.F6), "Conjura 'meow' (solta o que esta segurando / lida com aliado segurado).");
            KeySelfMiner = Config.Bind("Teclas/AutoMagia", "SelfMinerador", new KeyboardShortcut(KeyCode.Keypad7), "Auto-magia MINERADOR ('dig the tunnel'): equipa o chapeu de minerador em voce.");
            KeySelfFormal = Config.Bind("Teclas/AutoMagia", "SelfTrajeFormal", new KeyboardShortcut(KeyCode.Keypad8), "Auto-magia TRAJE FORMAL ('dress for tea'): equipa o chapeu formal (top hat) em voce.");
            KeySelfSombrero = Config.Bind("Teclas/AutoMagia", "SelfSombreiro", new KeyboardShortcut(KeyCode.Keypad9), "Auto-magia SOMBREIRO ('dance with the cactus'): equipa o sombreiro em voce.");
            KeySelfRoyal = Config.Bind("Teclas/AutoMagia", "SelfRealeza", new KeyboardShortcut(KeyCode.Keypad0), "Auto-magia REALEZA ('you are royal now'): equipa a coroa em voce.");
            KeySelfChristmas = Config.Bind("Teclas/AutoMagia", "SelfFelizNatal", new KeyboardShortcut(KeyCode.KeypadEnter), "Auto-magia FELIZ NATAL ('merry christmas'): equipa o chapeu de Papai Noel em voce.");
            KeySelfCowboy = Config.Bind("Teclas/AutoMagia", "SelfCauboi", new KeyboardShortcut(KeyCode.KeypadPeriod), "Auto-magia CAUBOI ('saddle the sunset'): equipa o chapeu de cauboi em voce.");
            KeySelfViking = Config.Bind("Teclas/AutoMagia", "SelfViking", new KeyboardShortcut(KeyCode.KeypadMinus),
                "VIKING ('awaken the viking'): vivo = equipa o elmo viking em voce; MORTO (hp<=0) = BOTAO DE REANIMACAO (Revive() do jogo, +100 HP no lugar).");
            CfgReviveBotsToo = Config.Bind("Solo/Vida", "ReviveBotsToo", true,
                "true = ao reanimar com o botao viking, bots (jogadores locais Active) mortos tambem sao reanimados.");

            var harmony = new Harmony(PluginGuid);
            try
            {
                SoloPatches.PatchAll(harmony);
                Log.LogInfo("[SoloMagias] patches aplicados (Ready, IsMagicButton). Feed de microfone e teclas monitorados em Update.");
            }
            catch (Exception ex)
            {
                Log.LogError("[SoloMagias] falha ao aplicar patches: " + ex);
            }
            Log.LogInfo("[SoloMagias] carregado. Solo: voz via microfone direto + F1-F6 (utilitarias) lancam as magias de fantasia - com a varinha na mao. (Teclado numerico 1-9,0 removido: slots sem tecla por padrao.)");
        }

        // Migracao: quem ja tinha Alpha1..Alpha9/Alpha0 salvo no .cfg perde o
        // atalho (None) em vez de continuar conjurando no teclado numerico.
        // Outras teclas religadas manualmente no .cfg sao preservadas.
        void MigrateNumericRowKeys()
        {
            try
            {
                bool changed = false;
                for (int i = 0; i < SlotKeys.Length; i++)
                {
                    var entry = SlotKeys[i];
                    if (entry == null) continue;
                    KeyCode mk = entry.Value.MainKey;
                    if (mk >= KeyCode.Alpha0 && mk <= KeyCode.Alpha9)
                    {
                        entry.Value = new KeyboardShortcut(KeyCode.None);
                        changed = true;
                    }
                }
                if (changed)
                {
                    Config.Save();
                    Log.LogInfo("[SoloMagias] atalhos do teclado numerico (1-9,0) removidos dos slots de magia (migrado no .cfg).");
                }
            }
            catch (Exception ex) { Log.LogWarning("[SoloMagias] migracao do teclado numerico falhou: " + ex.Message); }
        }

        void Update()
        {
            if (!CfgEnabled.Value) return;
            SoloRuntime.Tick();
        }

        void OnGUI()
        {
            if (!CfgEnabled.Value) return;
            int oldLabel = GUI.skin.label.fontSize;
            int oldButton = GUI.skin.button.fontSize;
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.022f), 14, 24);
            GUI.skin.label.fontSize = fs;
            GUI.skin.button.fontSize = fs + 2;
            try
            {
                if (SoloRuntime.PlayerDead)
                {
                    var rb = new Rect(Screen.width / 2f - 150, Screen.height - 175, 300, 46);
                    if (GUI.Button(rb, "Reanimar")) SoloRuntime.TryRevive();
                }
                string t = SoloRuntime.ToastText;
                if (!string.IsNullOrEmpty(t) && Time.time <= SoloRuntime.ToastUntil)
                {
                    var r = new Rect(Screen.width / 2f - 320, Screen.height - 110, 640, 34);
                    GUI.Box(r, t); // estilo box centraliza o texto
                }
            }
            finally { GUI.skin.label.fontSize = oldLabel; GUI.skin.button.fontSize = oldButton; }
        }
    }

    // ------------------------------------------------------------------ patches
    internal static class SoloPatches
    {
        internal static Type GameLogicType, CPCType, MagicFXType, CharacterBaseType;
        internal static MethodInfo PlayersCountMethod;

        public static void PatchAll(Harmony harmony)
        {
            GameLogicType = FindType("GameLogic");
            CPCType = FindType("ControllerPlayerCharacter");
            MagicFXType = FindType("MagicFX");
            CharacterBaseType = FindType("CharacterBase");
            if (CharacterBaseType != null)
                PlayersCountMethod = AccessTools.Method(CharacterBaseType, "PlayersCount");

            var ready = GameLogicType != null ? AccessTools.Method(GameLogicType, "Ready") : null;
            if (ready != null)
                harmony.Patch(ready, postfix: new HarmonyMethod(typeof(SoloPatches), nameof(ReadyPostfix)));

            var isMagic = MagicFXType != null ? AccessTools.Method(MagicFXType, "IsMagicButton") : null;
            if (isMagic != null)
                harmony.Patch(isMagic, postfix: new HarmonyMethod(typeof(SoloPatches), nameof(IsMagicButtonPostfix)));

            var handleWand = CPCType != null ? AccessTools.Method(CPCType, "HandleMagicWand") : null;
            if (handleWand != null)
            {
                harmony.Patch(handleWand,
                    prefix: new HarmonyMethod(typeof(SoloPatches), nameof(HandleMagicWandPrefix)),
                    postfix: new HarmonyMethod(typeof(SoloPatches), nameof(HandleMagicWandPostfix)));
            }

            // Driver principal: o Update() do plugin BepInEx nao roda de forma
            // confiavel apos a troca de cena neste jogo (observado em teste).
            // ActiveUpdate() roda todo frame no jogador local em gameplay.
            var activeUpdate = CPCType != null ? AccessTools.Method(CPCType, "ActiveUpdate") : null;
            if (activeUpdate != null)
                harmony.Patch(activeUpdate, postfix: new HarmonyMethod(typeof(SoloPatches), nameof(ActiveUpdatePostfix)));

            // Friendly fire: HitFireball (dono identificavel) + tick do FireballThunder.
            var hitFireball = CPCType != null ? AccessTools.Method(CPCType, "HitFireball") : null;
            if (hitFireball != null)
                harmony.Patch(hitFireball, prefix: new HarmonyMethod(typeof(SoloPatches), nameof(HitFireballPrefix)));
            var damage = CPCType != null ? AccessTools.Method(CPCType, "Damage") : null;
            if (damage != null)
                harmony.Patch(damage,
                    prefix: new HarmonyMethod(typeof(SoloPatches), nameof(DamagePrefix)),
                    postfix: new HarmonyMethod(typeof(SoloPatches), nameof(DamagePostfix)));
        }

        public static Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] ts;
                try { ts = asm.GetTypes(); } catch { continue; }
                foreach (var t in ts)
                    if (t.FullName == name || t.Name == name) return t;
            }
            return null;
        }

        public static bool IsSolo()
        {
            try
            {
                if (PlayersCountMethod != null)
                {
                    int n = (int)PlayersCountMethod.Invoke(null, null);
                    return n <= 1;
                }
            }
            catch { }
            return true; // sem como contar: assume solo (offline nao tem como ter pares)
        }

        public static void ReadyPostfix(ref bool __result)
        {
            if (!MeowgicSoloMagiasPlugin.CfgEnabled.Value) return;
            if (!MeowgicSoloMagiasPlugin.CfgForceReadySolo.Value) return;
            if (__result) return;
            if (IsSolo()) __result = true;
        }

        public static void IsMagicButtonPostfix(bool up, ref bool __result)
        {
            if (!MeowgicSoloMagiasPlugin.CfgEnabled.Value) return;
            if (up) return;
            if (SoloRuntime.MagicButtonWindowFrame >= Time.frameCount) __result = true;
        }

        public static void HandleMagicWandPrefix(object __instance)
        {
            SoloRuntime.CapturedSpell = SoloRuntime.ReadLastSpell(__instance);
        }

        public static void HandleMagicWandPostfix(object __instance)
        {
            try { SoloRuntime.ApplySelfCastIfCosmetic(__instance, SoloRuntime.CapturedSpell); }
            catch (Exception ex) { MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] auto-magia falhou: " + ex.Message); }
            SoloRuntime.CapturedSpell = null;
        }

        static MethodInfo _mFindPlayer, _mGetOwner;
        static float _nextFfLog;
        public static bool HitFireballPrefix(object __instance, object fb)
        {
            try
            {
                if (!MeowgicSoloMagiasPlugin.CfgEnabled.Value || !MeowgicSoloMagiasPlugin.CfgNoFriendlyFire.Value) return true;
                if (fb == null || __instance == null) return true;
                if (_mGetOwner == null) _mGetOwner = AccessTools.Method(fb.GetType(), "GetOwner");
                if (_mGetOwner == null) return true;
                int owner = (int)_mGetOwner.Invoke(fb, null);
                if (_mFindPlayer == null && CharacterBaseType != null)
                    _mFindPlayer = AccessTools.Method(CharacterBaseType, "Find");
                object ownerPlayer = null;
                if (_mFindPlayer != null)
                {
                    try { ownerPlayer = _mFindPlayer.Invoke(null, new object[] { owner }); } catch { }
                }
                if (ownerPlayer == null) return true; // magia de monstro/ambiente: dano normal
                // Uniao com o mod-nemesis: projétil entre jogadores ja e
                // compensado la (dano numerico uma vez por projetil); aqui so
                // bloqueamos o resto (efeito/queimadura) como sempre.
                SoloRuntime.MarkCompensated(fb, owner);
                // preserva chapeu cosmetico (minerador/realeza/etc.) sem dano/queimadura/push
                SoloRuntime.ApplyHatFromFireball(__instance, fb);
                if (Time.time >= _nextFfLog)
                {
                    _nextFfLog = Time.time + 5f;
                    MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] friendly fire bloqueado (dono=" + owner + ", dano de magia ignorado; chapeu cosmetico preservado).");
                }
                return false;
            }
            catch { return true; }
        }

        public static bool DamagePrefix(int damage)
        {
            try
            {
                var st = new System.Diagnostics.StackTrace(1, false);
                // caller logo acima do Damage (frame 0 = este prefixo, 1 = Damage)
                try
                {
                    var cm = st.FrameCount > 2 && st.GetFrame(2) != null ? st.GetFrame(2).GetMethod() : null;
                    SoloRuntime.LastDamageCaller = cm != null
                        ? (cm.DeclaringType != null ? cm.DeclaringType.Name + "." : "") + cm.Name : "?";
                }
                catch { }
                if (!MeowgicSoloMagiasPlugin.CfgEnabled.Value || !MeowgicSoloMagiasPlugin.CfgNoFriendlyFire.Value) return true;
                for (int i = 0; i < st.FrameCount && i < 14; i++)
                {
                    var m = st.GetFrame(i) != null ? st.GetFrame(i).GetMethod() : null;
                    var dt = m != null ? m.DeclaringType : null;
                    if (dt != null && dt.Name == "FireballThunder") return false;
                }
            }
            catch { }
            return true;
        }

        public static void DamagePostfix(object __instance, int damage)
        {
            try { SoloRuntime.RecordDamage(__instance, damage); } catch { }
        }

        static bool _inTick;
        public static void ActiveUpdatePostfix()
        {
            if (_inTick) return;
            if (!MeowgicSoloMagiasPlugin.CfgEnabled.Value) return;
            _inTick = true;
            try { SoloRuntime.Tick(); }
            catch (Exception ex) { MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] tick erro: " + ex.Message); }
            finally { _inTick = false; }
        }
    }

    // ------------------------------------------------------------------ runtime
    internal static class SoloRuntime
    {
        // janela em que IsMagicButton() responde true (simula segurar a varinha)
        public static int MagicButtonWindowFrame = -1;

        static object _player;
        static float _nextPlayerScan, _nextMicLog, _nextSpellLog, _nextWandLog;
        static Type _subType;
        static FieldInfo _fSubInstance, _fSubSubscribed, _fSubDelegate, _fSubMaxVol;
        static bool _subCached;
        static readonly List<string> _spellNames = new List<string>();   // fireballs[] aplicaveis (sem DLC)
        static readonly List<int> _spellCosts = new List<int>();
        static readonly List<object> _spellObjects = new List<object>(); // objetos Fireball paralelos a _spellNames
        static string _spellSignature = "";
        static float _nextSpellRefresh;
        static bool _hatsLogged;

        // reflexao cacheada do jogador
        static FieldInfo _fFireballs, _fLastSpell, _fStamina, _fDefaultHealth, _fHats;
        static MethodInfo _mActivePlayer, _mActivateHat, _mHealth, _mAddHealth, _mRevive, _mAllPlayers;
        static Type _interactiveItemSNType, _supporterPackType, _activateHatType;
        static FieldInfo _fHatName;
        static bool _typesCached;

        // auto-magia (chapeu em si) + regen de vida
        public static string CapturedSpell;
        static float _regenAccum;
        static bool _regenMaxLogged;
        static float _lastDamageTime = -999f;
        static float _nextDamageLog;
        public static string LastDamageCaller = "?";
        static int _lastTickFrame = -1;
        public static bool PlayerDead;
        public static int LastHp = 100;

        // aviso em tela (plugin OnGUI) + cast pendente com retry
        public static string ToastText = "";
        public static float ToastUntil;
        static string _pendingSpell;
        static float _pendingCost, _pendingStaminaAtCast, _pendingExpiry;

        public static void ShowToast(string text, float seconds)
        {
            ToastText = text;
            ToastUntil = Time.time + seconds;
        }

        public static void RecordDamage(object instance, int damage)
        {
            if (instance == null || damage <= 0) return;
            if (_player != null && !ReferenceEquals(instance, _player)) return;
            _lastDamageTime = Time.time;
            _regenAccum = 0f;
            if (Time.time >= _nextDamageLog)
            {
                _nextDamageLog = Time.time + 2f;
                string hp = "?";
                try
                {
                    CacheTypes();
                    if (_mHealth != null && _player != null) hp = ((int)_mHealth.Invoke(_player, null)).ToString();
                }
                catch { }
                MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] dano recebido: -" + damage +
                    " (via " + LastDamageCaller + ", hp agora=" + hp + "). Regen pausa por " +
                    MeowgicSoloMagiasPlugin.CfgRegenDelay.Value.ToString("0") + "s.");
            }
        }

        //  nome canonico (EN, como em Fireball.spell) | rotulo PT | token no nome do prefab
        static readonly string[][] CosmeticAliases = new[]
        {
            new[] { "dig the tunnel", "minerador", "Miner" },
            new[] { "dress for tea", "traje formal", "Tophat" },
            new[] { "dance with the cactus", "sombreiro", "Sombrero" },
            new[] { "you are royal now", "realeza", "Crown", "you are royal" },
            new[] { "merry christmas", "feliz natal", "Santa" },
            new[] { "saddle the sunset", "caubói", "Cowboy", "cowboy" },
            new[] { "awaken the viking", "chapeu viking", "Viking" },
        };

        // microfone direto
        static string _micDevice;
        static AudioClip _micClip;
        static bool _micStarted;
        static int _lastMicPos;
        static int _micRate = 16000; // taxa alvo do Vosk
        static int _clipRate = 16000; // taxa real do clip aberto pelo Unity
        static float _nextMicDevCheck;
        // DSP do feed: reamostragem (clipRate -> 16k) + passa-altas + AGC + gate
        static readonly List<float> _rawSamples = new List<float>();
        static long _rawBase;      // indice absoluto do _rawSamples[0]
        static long _rawReceived;  // total de amostras cruas recebidas
        static double _resamplePos;
        static float _hpPrevX, _hpPrevY, _hpAlpha = 0.966f;
        static float _micGainState = 1f;
        public static void Tick()
        {
            if (Time.frameCount == _lastTickFrame) return; // Update + ActiveUpdate nao duplicam o tick
            _lastTickFrame = Time.frameCount;
            try { TickPlayerAndHotkeys(); }
            catch (Exception ex) { MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] TickPlayer erro: " + ex.Message); }
            try { TickRegen(); }
            catch (Exception ex) { MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] regen erro: " + ex.Message); }
            if (MeowgicSoloMagiasPlugin.CfgDirectMic.Value)
            {
                try { TickDirectMic(); }
                catch (Exception ex) { MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] mic erro: " + ex.Message); }
            }
        }

        static void CacheTypes()
        {
            if (_typesCached) return;
            _typesCached = true;
            var cpc = SoloPatches.CPCType;
            if (cpc != null)
            {
                _fFireballs = AccessTools.Field(cpc, "fireballs");
                _fLastSpell = AccessTools.Field(cpc, "LastSpell");
                _fStamina = AccessTools.Field(cpc, "stamina");
                _fDefaultHealth = AccessTools.Field(cpc, "defaultHealth");
                _fHats = AccessTools.Field(cpc, "hats");
                _mActivateHat = AccessTools.Method(cpc, "_ActivateHat");
                _mHealth = AccessTools.Method(cpc, "Health");
                _mAddHealth = AccessTools.Method(cpc, "AddHealth");
                _mRevive = AccessTools.Method(cpc, "Revive");
            }
            if (SoloPatches.CharacterBaseType != null)
            {
                _mActivePlayer = AccessTools.Method(SoloPatches.CharacterBaseType, "ActivePlayer");
                _mAllPlayers = AccessTools.Method(SoloPatches.CharacterBaseType, "AllPlayers");
            }
            _interactiveItemSNType = SoloPatches.FindType("InteractiveItemSN");
            _supporterPackType = SoloPatches.FindType("SupporterPack");
            _activateHatType = SoloPatches.FindType("FireballActivateHat");
            if (_activateHatType != null) _fHatName = AccessTools.Field(_activateHatType, "hat");
            MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] tipos: CPC=" + (cpc != null) +
                " ActivePlayer=" + (_mActivePlayer != null) + " InteractiveItemSN=" + (_interactiveItemSNType != null) +
                " _ActivateHat=" + (_mActivateHat != null) + " AddHealth=" + (_mAddHealth != null));
        }

        static object GetActivePlayer()
        {
            try { return _mActivePlayer != null ? _mActivePlayer.Invoke(null, null) : null; }
            catch { return null; }
        }

        static void TickPlayerAndHotkeys()
        {
            if (Time.time < _nextPlayerScan && _player != null) { /* segue para checar teclas */ }
            else
            {
                _nextPlayerScan = Time.time + 0.5f;
                CacheTypes();
                object p = GetActivePlayer();
                if (!ReferenceEquals(p, _player))
                {
                    _player = p;
                    _spellSignature = "";
                    if (p != null)
                        MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] jogador local detectado; lendo lista de magias (fireballs[])...");
                }
            }
            if (_player == null) return;

            if (Time.time >= _nextSpellRefresh)
            {
                _nextSpellRefresh = Time.time + 0.5f;
                RefreshSpellList();
            }

            if (!MeowgicSoloMagiasPlugin.CfgHotkeyCasting.Value) return;
            for (int i = 0; i < 10; i++)
            {
                if (i < _spellNames.Count && MeowgicSoloMagiasPlugin.SlotKeys[i].Value.IsDown())
                    Cast(_spellNames[i], i < _spellCosts.Count ? _spellCosts[i] : 0);
            }
            if (MeowgicSoloMagiasPlugin.KeyFly.Value.IsDown()) Cast("fly", 0);
            if (MeowgicSoloMagiasPlugin.KeyStop.Value.IsDown()) Cast("stop", 0);
            if (MeowgicSoloMagiasPlugin.KeyPush.Value.IsDown()) Cast("push", 0);
            if (MeowgicSoloMagiasPlugin.KeySpark.Value.IsDown()) Cast("spark", 0);
            if (MeowgicSoloMagiasPlugin.KeyWandSurprise.Value.IsDown()) Cast("wand surprise me", 0);
            if (MeowgicSoloMagiasPlugin.KeyMeow.Value.IsDown()) Cast("meow", 0);
            TickPendingCast();
            if (MeowgicSoloMagiasPlugin.CfgSelfCastCosmetic.Value)
            {
                if (MeowgicSoloMagiasPlugin.KeySelfMiner.Value.IsDown()) CastOnSelf(0);
                if (MeowgicSoloMagiasPlugin.KeySelfFormal.Value.IsDown()) CastOnSelf(1);
                if (MeowgicSoloMagiasPlugin.KeySelfSombrero.Value.IsDown()) CastOnSelf(2);
                if (MeowgicSoloMagiasPlugin.KeySelfRoyal.Value.IsDown()) CastOnSelf(3);
                if (MeowgicSoloMagiasPlugin.KeySelfChristmas.Value.IsDown()) CastOnSelf(4);
                if (MeowgicSoloMagiasPlugin.KeySelfCowboy.Value.IsDown()) CastOnSelf(5);
                if (MeowgicSoloMagiasPlugin.KeySelfViking.Value.IsDown())
                {
                    if (PlayerDead) TryRevive();
                    else CastOnSelf(6);
                }
            }
        }

        public static string ReadLastSpell(object player)
        {
            try
            {
                CacheTypes();
                return _fLastSpell != null ? _fLastSpell.GetValue(player) as string : null;
            }
            catch { return null; }
        }

        static bool SpellMatchesCosmetic(string spell, int idx)
        {
            if (string.IsNullOrEmpty(spell)) return false;
            var a = CosmeticAliases[idx];
            string s = spell.Trim();
            // "you are royal now" (canonico) tambem aparece como "you are royal"
            string sNoNow = s.EndsWith(" now", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s;
            if (string.Equals(s, a[0], StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, a[1], StringComparison.OrdinalIgnoreCase)
                || string.Equals(sNoNow, a[0], StringComparison.OrdinalIgnoreCase)) return true;
            for (int i = 3; i < a.Length; i++)
                if (string.Equals(s, a[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static object FindCosmeticEntry(int idx, out string hatName)
        {
            hatName = null;
            var a = CosmeticAliases[idx];
            foreach (var fb in _spellObjects)
            {
                var t = fb.GetType();
                string spell = t.GetField("spell") != null ? (string)t.GetField("spell").GetValue(fb) : null;
                string goName = ((Component)fb).gameObject != null ? ((Component)fb).gameObject.name : "";
                bool hit = SpellMatchesCosmetic(spell, idx)
                        || (!string.IsNullOrEmpty(goName) && goName.IndexOf(a[2], StringComparison.OrdinalIgnoreCase) >= 0);
                if (!hit) continue;
                if (_activateHatType != null && _fHatName != null)
                {
                    var comp = ((Component)fb).GetComponent(_activateHatType);
                    if (comp != null) hatName = _fHatName.GetValue(comp) as string;
                }
                return fb;
            }
            return null;
        }

        static readonly HashSet<string> _compensatedKeys = new HashSet<string>();

        public static void MarkCompensated(object fb, int owner)
        {
            try
            {
                var c = fb as Component;
                if (c == null) return;
                _compensatedKeys.Add("owner:" + owner + ":" + c.GetInstanceID());
                if (_compensatedKeys.Count > 400) _compensatedKeys.Clear();
            }
            catch { }
        }

        public static bool WasCompensated(object fb, int owner)
        {
            try
            {
                var c = fb as Component;
                return c != null && _compensatedKeys.Contains("owner:" + owner + ":" + c.GetInstanceID());
            }
            catch { return false; }
        }

        public static void ApplyHatFromFireball(object player, object fireballObj)
        {
            try
            {
                CacheTypes();
                if (_activateHatType == null || _fHatName == null || _mActivateHat == null || fireballObj == null) return;
                var comp = ((Component)fireballObj).GetComponent(_activateHatType);
                if (comp == null) return;
                string hat = _fHatName.GetValue(comp) as string;
                if (!string.IsNullOrEmpty(hat)) _mActivateHat.Invoke(player, new object[] { hat });
            }
            catch { }
        }

        static bool ApplyHatTo(object player, int idx, string via)
        {
            CacheTypes();
            object fb = FindCosmeticEntry(idx, out string hatName);
            if (fb == null)
            {
                MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] auto-magia '" + CosmeticAliases[idx][1] + "' (" + via +
                    "): entrada nao encontrada em fireballs[]. Verifique a lista de magias no log.");
                return false;
            }
            if (string.IsNullOrEmpty(hatName) || _mActivateHat == null)
            {
                MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] auto-magia '" + CosmeticAliases[idx][1] + "' (" + via +
                    "): Fireball sem FireballActivateHat.hat (hat='" + hatName + "').");
                return false;
            }
            _mActivateHat.Invoke(player, new object[] { hatName });
            MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] AUTO-MAGIA em voce: '" + CosmeticAliases[idx][1] + "' (" +
                CosmeticAliases[idx][0] + ") -> chapeu '" + hatName + "' equipado via " + via + ".");
            return true;
        }

        public static void ApplySelfCastIfCosmetic(object player, string capturedSpell)
        {
            if (player == null || string.IsNullOrEmpty(capturedSpell)) return;
            if (!MeowgicSoloMagiasPlugin.CfgEnabled.Value || !MeowgicSoloMagiasPlugin.CfgSelfCastCosmetic.Value) return;
            for (int i = 0; i < CosmeticAliases.Length; i++)
                if (SpellMatchesCosmetic(capturedSpell, i)) { ApplyHatTo(player, i, "conjuraçao normal"); return; }
        }

        static float _nextSelfCast;
        static void CastOnSelf(int idx)
        {
            if (_player == null) return;
            if (Time.time < _nextSelfCast) return; // segurando a tecla nao repete todo frame
            _nextSelfCast = Time.time + 0.5f;
            if (ApplyHatTo(_player, idx, "tecla")) return;
            // fallback: conjuraçao normal pela pipeline (projetil/chama)
            Cast(CosmeticAliases[idx][0], 0);
        }

        // Botao de reanimacao (KP- / botao em tela quando morto): usa o caminho
        // oficial do jogo - ControllerPlayerCharacter.Revive() -> ERespawn ->
        // Respawn(100, 80, zero, false), o mesmo da ItemSyringe. Revive no lugar,
        // sem warp. Aplica o chapéu viking antes (a magia tema do botao).
        public static void TryRevive()
        {
            if (_player == null) return;
            CacheTypes();
            if (_mRevive == null)
            {
                ShowToast("Revive() nao encontrado nesta versao do jogo.", 4f);
                return;
            }
            try { ApplyHatTo(_player, 6, "reanimacao"); } catch { }
            int revived = 0;
            try
            {
                _mRevive.Invoke(_player, null);
                revived++;
                _lastDamageTime = Time.time;
                _regenAccum = 0f;
                PlayerDead = false;
            }
            catch (Exception ex) { MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] revive falhou: " + ex.Message); }

            if (MeowgicSoloMagiasPlugin.CfgReviveBotsToo.Value && _mAllPlayers != null)
            {
                try
                {
                    var all = _mAllPlayers.Invoke(null, new object[] { false }) as Array;
                    if (all != null)
                    {
                        foreach (var p in all)
                        {
                            if (p == null || ReferenceEquals(p, _player)) continue;
                            try
                            {
                                int hp = _mHealth != null ? (int)_mHealth.Invoke(p, null) : 100;
                                if (hp <= 0) { _mRevive.Invoke(p, null); revived++; }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            ShowToast(revived > 0 ? "Reanimado! (chapeu viking)" : "Nada para reanimar.", 3f);
            MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] REANIMACAO (chapeu viking) aplicada em " + revived + " jogador(es).");
        }

        static void TickRegen()
        {
            if (!MeowgicSoloMagiasPlugin.CfgRegenEnabled.Value) return;
            if (_player == null) return;
            if (Time.timeScale <= 0f) return;
            CacheTypes();
            if (_mHealth == null || _mAddHealth == null) return;
            int hp = (int)_mHealth.Invoke(_player, null);
            LastHp = hp;
            PlayerDead = hp <= 0;
            int maxHp = 100;
            if (_fDefaultHealth != null)
            {
                int d = (int)_fDefaultHealth.GetValue(_player);
                if (d > 0) maxHp = d;
            }
            if (!_regenMaxLogged)
            {
                _regenMaxLogged = true;
                MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] regen de vida: maxHP=" + maxHp + ", taxa=" +
                    MeowgicSoloMagiasPlugin.CfgRegenPercent.Value + "%/s (~" + (maxHp * MeowgicSoloMagiasPlugin.CfgRegenPercent.Value / 100f) + " HP/s).");
            }
            if (hp <= 0 || hp >= maxHp) { _regenAccum = 0f; return; } // nao revive morto nem passa do max
            if (Time.time - _lastDamageTime < MeowgicSoloMagiasPlugin.CfgRegenDelay.Value) { _regenAccum = 0f; return; }
            _regenAccum += Time.deltaTime * (maxHp * MeowgicSoloMagiasPlugin.CfgRegenPercent.Value / 100f);
            int add = (int)_regenAccum;
            if (add >= 1)
            {
                _regenAccum -= add;
                _mAddHealth.Invoke(_player, new object[] { add });
            }
        }

        static void RefreshSpellList()
        {
            if (_fFireballs == null || _player == null) return;
            try
            {
                var arr = _fFireballs.GetValue(_player) as Array;
                if (arr == null) return;
                var names = new List<string>();
                var costs = new List<int>();
                var objs = new List<object>();
                foreach (var fb in arr)
                {
                    if (fb == null) continue;
                    var t = fb.GetType();
                    string spell = t.GetField("spell") != null ? (string)t.GetField("spell").GetValue(fb) : null;
                    if (string.IsNullOrEmpty(spell)) continue;
                    // respeita DLC: magias com componente SupporterPack ficam fora
                    if (_supporterPackType != null)
                    {
                        var comp = ((Component)fb).GetComponent(_supporterPackType);
                        if (comp != null) continue;
                    }
                    int cost = 0;
                    var fSt = t.GetField("stamina");
                    if (fSt != null) cost = (int)fSt.GetValue(fb);
                    if (!names.Contains(spell)) { names.Add(spell); costs.Add(cost); objs.Add(fb); }
                }
                string sig = string.Join("|", names.ToArray());
                if (sig != _spellSignature)
                {
                    _spellSignature = sig;
                    _spellNames.Clear(); _spellNames.AddRange(names);
                    _spellCosts.Clear(); _spellCosts.AddRange(costs);
                    _spellObjects.Clear(); _spellObjects.AddRange(objs);
                    if (!_hatsLogged && _fHats != null)
                    {
                        _hatsLogged = true;
                        try
                        {
                            var hats = _fHats.GetValue(_player) as Array;
                            if (hats != null)
                            {
                                var hn = new List<string>();
                                foreach (var h in hats) hn.Add(((Component)h).gameObject.name);
                                MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] chapeus disponiveis (hats[]): " + string.Join(", ", hn.ToArray()));
                            }
                        }
                        catch { }
                    }
                    if (Time.time >= _nextSpellLog)
                    {
                        _nextSpellLog = Time.time + 5f;
                        var parts = new List<string>();
                        for (int i = 0; i < names.Count && i < 10; i++)
                            parts.Add(names[i] + " (custo " + costs[i] + ")");
                        MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] magias nas teclas: " + string.Join(", ", parts.ToArray()) +
                            " | F1=fly F2=stop F3=push F4=spark F5=wand surprise me F6=meow (varinha na mao!)");
                    }
                }
            }
            catch (Exception ex)
            {
                if (Time.time >= _nextSpellLog)
                {
                    _nextSpellLog = Time.time + 10f;
                    MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] falha ao ler fireballs[]: " + ex.Message);
                }
            }
        }

        static void Cast(string spell, int cost)
        {
            if (_player == null || _fLastSpell == null || string.IsNullOrEmpty(spell)) return;
            // sem varinha equipada o jogo nao conjura (limpa em silencio): avisa em tela + log
            if (!HasWand(_player))
            {
                ShowToast("Pegue a varinha (item de magias na mao) para conjurar!", 4f);
                if (Time.time >= _nextWandLog)
                {
                    _nextWandLog = Time.time + 10f;
                    MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] sem varinha equipada: o jogo nao conjura. Pegue a varinha (mao/item de magias) e tente de novo.");
                }
            }
            float stNow = 999f;
            if (_fStamina != null) { try { stNow = (float)_fStamina.GetValue(_player); } catch { } }
            if (MeowgicSoloMagiasPlugin.CfgFreeSpells.Value && cost > 0 && stNow < cost)
            {
                _fStamina.SetValue(_player, cost);
                stNow = cost;
            }
            _fLastSpell.SetValue(_player, spell);
            MagicButtonWindowFrame = Time.frameCount + 3; // PushToSpell aceita via patch em IsMagicButton
            _pendingSpell = spell;
            _pendingCost = cost;
            _pendingStaminaAtCast = stNow;
            _pendingExpiry = Time.time + 2.5f;
            MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] conjurando '" + spell + "' pela tecla (LastSpell da pipeline do jogo, custo " + cost + ", stamina " + stNow.ToString("0") + ").");
        }

        // O HandleMagicWand roda DENTRO do ActiveUpdate, antes do nosso Tick (postfix).
        // Se ele nao consumiu a magia na primeira tentativa (pausa, troca de frame,
        // varinha equipada no meio do caminho...), reafirmamos LastSpell por ate 2,5s.
        // Consumo detectado: LastSpell mudou/limpou OU a stamina caiu (jogo cobrou o custo).
        static void TickPendingCast()
        {
            if (_pendingSpell == null || _player == null || _fLastSpell == null) return;
            string cur = null;
            try { cur = _fLastSpell.GetValue(_player) as string; } catch { }
            float stNow = 999f;
            if (_fStamina != null) { try { stNow = (float)_fStamina.GetValue(_player); } catch { } }
            bool consumed = !string.Equals(cur, _pendingSpell, StringComparison.OrdinalIgnoreCase)
                || (_pendingCost > 0 && stNow < _pendingStaminaAtCast - 0.01f);
            if (consumed) { _pendingSpell = null; return; }
            if (Time.time > _pendingExpiry)
            {
                string why = !HasWand(_player) ? "sem varinha na mao"
                    : (_pendingCost > 0 && stNow < _pendingCost ? "stamina insuficiente (" + stNow.ToString("0") + " < " + _pendingCost + ")" : "jogo pausado/sem janela");
                ShowToast("Magia '" + _pendingSpell + "' nao saiu: " + why + ".", 4f);
                MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] magia '" + _pendingSpell +
                    "' nao consumida em 2,5s (" + why + ").");
                _pendingSpell = null;
                return;
            }
            _fLastSpell.SetValue(_player, _pendingSpell);
            MagicButtonWindowFrame = Time.frameCount + 3;
        }

        static bool HasWand(object player)
        {
            // FindByPlayer(meuNetworkId, Placement=2 (mao com varinha), true) + componente MagicWand.
            // Se a reflexao falhar, retorna true para nao bloquear a conjuracao.
            try
            {
                if (_interactiveItemSNType == null) return true;
                var m = AccessTools.Method(_interactiveItemSNType, "FindByPlayer");
                if (m == null) return true;
                int id = (int)player.GetType().GetMethod("GetNetworkId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                             .Invoke(player, null);
                var placementType = _interactiveItemSNType.GetNestedType("Placement");
                var placement = placementType != null ? Enum.ToObject(placementType, 2) : (object)2;
                var item = m.Invoke(null, new object[] { id, placement, true });
                return item != null;
            }
            catch { return true; }
        }

        // ------------------------------------------------------------ mic direto
        static void TickDirectMic()
        {
            // localiza DissonanceVoskSubscriber.instance e seu delegate (cacheado)
            if (!_subCached)
            {
                _subCached = true;
                _subType = SoloPatches.FindType("DissonanceVoskSubscriber");
                if (_subType != null)
                {
                    _fSubInstance = AccessTools.Field(_subType, "instance");
                    _fSubSubscribed = AccessTools.Field(_subType, "_isSubscribed");
                    _fSubDelegate = AccessTools.Field(_subType, "OnVoskFrameCaptured");
                    _fSubMaxVol = AccessTools.Field(_subType, "maxVolume");
                }
            }
            if (_subType == null) return;
            object sub = _fSubInstance != null ? _fSubInstance.GetValue(null) : null;
            if (sub == null) return; // Vosk ainda nao inicializou / cena sem subscriber

            bool dissSubscribed = _fSubSubscribed != null && (bool)_fSubSubscribed.GetValue(sub);
            if (dissSubscribed)
            {
                if (_micStarted)
                {
                    StopMic();
                    MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] Dissonance subscrito: feed direto desligado (co-op vanilla).");
                }
                return;
            }

            var del = _fSubDelegate != null ? _fSubDelegate.GetValue(sub) as Action<short[]> : null;
            if (del == null) return; // VoskSpeechToText ainda nao registrou o callback

            if (!_micStarted)
            {
                if (!StartMic()) return;
            }
            else if (Time.time >= _nextMicDevCheck)
            {
                _nextMicDevCheck = Time.time + 2f;
                string want = DesiredMicDevice();
                if (want != null && want != _micDevice)
                {
                    StopMic();
                    if (!StartMic()) return;
                }
            }

            int pos = Microphone.GetPosition(_micDevice);
            if (pos < 0) return;
            int clipLen = _clipRate * 2;
            int available;
            if (pos >= _lastMicPos) available = pos - _lastMicPos;
            else available = pos + clipLen - _lastMicPos; // wrap do clip de 2s
            if (available <= 0 || available > _clipRate) { _lastMicPos = pos; return; }

            // le as amostras cruas (na taxa real do dispositivo) p/ a fila de reamostragem
            int readPos = _lastMicPos;
            int remaining = available;
            while (remaining > 0)
            {
                int take = Math.Min(Math.Min(remaining, 1600), clipLen - readPos);
                if (take <= 0) break;
                var buf = new float[take];
                if (_micClip == null || !_micClip.GetData(buf, readPos)) break;
                _rawSamples.AddRange(buf);
                _rawReceived += take;
                readPos = (readPos + take) % clipLen;
                remaining -= take;
            }
            _lastMicPos = pos;
            if (_rawSamples.Count == 0) return;

            // reamostra (interp. linear) clipRate -> 16kHz do Vosk + passa-altas
            var floats = new List<float>();
            double step = (double)_clipRate / _micRate;
            while (_resamplePos + 1 < _rawReceived)
            {
                long i0 = (long)Math.Floor(_resamplePos);
                float frac = (float)(_resamplePos - i0);
                int a = (int)(i0 - _rawBase);
                if (a < 0 || a + 1 >= _rawSamples.Count) break;
                float s0 = _rawSamples[a];
                float s = s0 + (_rawSamples[a + 1] - s0) * frac;
                float y = _hpAlpha > 0f ? _hpAlpha * (_hpPrevY + s - _hpPrevX) : s;
                _hpPrevX = s; _hpPrevY = y;
                floats.Add(y);
                _resamplePos += step;
            }
            long consumed = (long)Math.Floor(_resamplePos) - _rawBase;
            if (consumed > 8192)
            {
                _rawSamples.RemoveRange(0, (int)consumed);
                _rawBase += consumed;
            }
            if (floats.Count == 0) return;

            float sumSq = 0f;
            foreach (float f in floats) sumSq += f * f;
            float rms = Mathf.Sqrt(sumSq / floats.Count);
            bool gated = MeowgicSoloMagiasPlugin.CfgMicNoiseGate.Value > 0f
                && rms < MeowgicSoloMagiasPlugin.CfgMicNoiseGate.Value;

            float gain;
            if (MeowgicSoloMagiasPlugin.CfgMicAgcEnabled.Value)
            {
                if (rms > 0.0005f)
                {
                    float desired = Mathf.Clamp(0.09f / rms, 0.3f, 20f);
                    float lg = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(_micGainState, 0.01f)), Mathf.Log(desired), 0.25f));
                    _micGainState = Mathf.Clamp(lg, 0.3f, 20f);
                }
                gain = _micGainState;
            }
            else gain = MeowgicSoloMagiasPlugin.CfgMicAmplify.Value;

            var chunk = new List<short>(floats.Count);
            float peak = 0f;
            foreach (float f in floats)
            {
                float s = gated ? 0f : f * gain;
                float a = Math.Abs(s);
                if (a > 0.85f) s = Math.Sign(s) * (0.85f + 0.15f * (float)Math.Tanh((a - 0.85f) / 0.15)); // soft-knee anti-distortion
                if (Math.Abs(s) > peak) peak = Math.Abs(s);
                chunk.Add((short)(Mathf.Clamp(s, -1f, 1f) * 32767f));
            }
            if (chunk.Count == 0) return;

            if (_fSubMaxVol != null) _fSubMaxVol.SetValue(sub, peak); // alimenta indicador "falando" do jogo
            try { del(chunk.ToArray()); }
            catch (Exception ex)
            {
                if (Time.time >= _nextMicLog)
                {
                    _nextMicLog = Time.time + 10f;
                    MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] erro no feed de microfone: " + ex.Message);
                }
            }
        }

        static string DesiredMicDevice()
        {
            try
            {
                var devices = Microphone.devices;
                if (devices == null || devices.Length == 0) return null;
                int idx = MeowgicSoloMagiasPlugin.CfgMicDeviceIndex.Value;
                if (idx < 0 || idx >= devices.Length) idx = 0;
                return devices[idx];
            }
            catch { return null; }
        }

        static bool StartMic()
        {
            try
            {
                var devices = Microphone.devices;
                if (devices == null || devices.Length == 0)
                {
                    if (Time.time >= _nextMicLog)
                    {
                        _nextMicLog = Time.time + 15f;
                        MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] nenhum microfone encontrado (Unity Microphone). Voz solo indisponivel - use as teclas 1-9/0 e F1-F6.");
                    }
                    return false;
                }
                int idx = MeowgicSoloMagiasPlugin.CfgMicDeviceIndex.Value;
                if (idx < 0 || idx >= devices.Length) idx = 0;
                _micDevice = devices[idx];
                _micClip = Microphone.Start(_micDevice, true, 2, _micRate);
                _clipRate = _micClip != null && _micClip.frequency > 0 ? _micClip.frequency : _micRate;
                int p0 = Microphone.GetPosition(_micDevice);
                _lastMicPos = p0 >= 0 ? p0 : 0;
                _rawSamples.Clear();
                _rawBase = 0; _rawReceived = 0; _resamplePos = 0;
                _hpPrevX = 0f; _hpPrevY = 0f;
                float hpHz = MeowgicSoloMagiasPlugin.CfgMicHighPassHz.Value;
                if (hpHz > 0f)
                {
                    float rc = 1f / (2f * Mathf.PI * hpHz);
                    _hpAlpha = rc / (rc + 1f / _micRate);
                }
                else _hpAlpha = 0f;
                float baseGain = MeowgicSoloMagiasPlugin.CfgMicAmplify.Value;
                _micGainState = baseGain > 0f ? baseGain : 1f;
                _micStarted = true;
                _nextMicDevCheck = Time.time + 2f;
                MeowgicSoloMagiasPlugin.Log.LogInfo("[SoloMagias] microfone direto iniciado: [" + idx + "] '" + _micDevice +
                    "' clip@" + _clipRate + "Hz" + (_clipRate != _micRate ? " (reamostrando ->16kHz)" : "") +
                    " -> Vosk (sem rede). AGC=" + MeowgicSoloMagiasPlugin.CfgMicAgcEnabled.Value +
                    " HP=" + hpHz.ToString("0") + "Hz gate=" + MeowgicSoloMagiasPlugin.CfgMicNoiseGate.Value.ToString("0.000") + ".");
                return true;
            }
            catch (Exception ex)
            {
                MeowgicSoloMagiasPlugin.Log.LogWarning("[SoloMagias] falha ao iniciar microfone: " + ex.Message);
                return false;
            }
        }

        static void StopMic()
        {
            try { if (_micDevice != null) Microphone.End(_micDevice); } catch { }
            _micStarted = false;
            _rawSamples.Clear();
            _rawBase = 0; _rawReceived = 0; _resamplePos = 0;
        }
    }
}
