// MeowgicNemesis - um "nemesis" para o Meowgic (Steam AppID 4252290):
// um clone TOTALMENTE PRETO do gato principal que aparece de tempos em
// tempos (intervalo sorteado por RNG a cada ciclo), persegue o jogador e
// conjura as magias DE ATAQUE do jogo (fireballs[] com dano > 0, sem
// cosmeticas de chapeu e sem magias de DLC SupporterPack).
//
// VIABILIDADE (engenharia reversa de Assembly-CSharp.dll + prova viva do
// mod-bots, que ja spawna gatos via NetworkInstantiate do prefab do jogador):
//   * Spawn: NetworkGameObject.NetworkInstantiate(playerPrefabToSpawn,...)
//     cria um ControllerPlayerCharacter identico ao jogador (mesmo caminho
//     dos bots companheiros) - visivel forcando skin layer 0 (visual de
//     jogador remoto) como em ForceBotVisible do mod-bots.
//   * Aparencia: as cores/pele/chapeu/varinha sao NetworkVariable<T>
//     (color, colorStars, colorBody, colorEye, colorSkin, colorHat, hat,
//     wand) com GetValue()/SetValue(). Copiamos as do jogador local e
//     depois pintamos TUDO de preto (clone, so que preto).
//   * Magias: FireFireball(ownerId, idx, pos, dir) - o mesmo disparo direto
//     dos bots, consumindo stamina via AddStamina. Filtramos fireballs[]
//     para so ataque: dano > 0 (cura = -5 fica fora), sem componente
//     FireballActivateHat (chapeu cosmetico) e sem SupporterPack (DLC).
//   * Movimento/virada: mesmo ponto dos bots - postfix em UpdateAxis
//     (MovementAxis/ActiveMovementAxis/TargetMovementAxis + targetRotation)
//     e GetAxis zerando o mouse do nemesis.
//
// Interacao com o mod-solo-magias (NoFriendlyFire): aquele mod bloqueia
// HitFireball de magias "de jogador" em jogadores e o dano em tick de
// FireballThunder. Como o nemesis e um "jogador" para o jogo, sem cuidado
// ele nao machucaria o voce nem voce machucaria ele por magia. Este mod
// detecta esse modo (reflexao em CfgNoFriendlyFire do mod solo) e compensa:
// no HitFireball, aplica o dano numerico da magia via Damage() direto
// (uma vez por projetil) nos dois sentidos. Sem o mod solo ligado, nada
// disso acontece e o dano vanilla (tick de queimadura etc.) vale normal.
//
// Ritual: primeiro aparecimento apos RNG(FirstDelayMin..Max); depois, a
// cada saida (morte ou sumico ao fim de ActiveSeconds), novo sorteio
// RNG(IntervalMin..Max). F12 invoca/bane na hora. Host/solo: o spawn via
// NetworkInstantiate exige NetworkManager como servidor (como os bots);
// em coop o host roda a IA e o nemesis replica para os clientes.

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MeowgicNemesis
{
    [BepInPlugin(PluginGuid, "Meowgic - Nemesis (clone obscuro)", PluginVersion)]
    public class MeowgicNemesisPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.nemesis";
        public const string PluginVersion = "1.9.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<KeyboardShortcut> KeySpawnNow;
        internal static ConfigEntry<float> FirstDelayMin, FirstDelayMax;
        internal static ConfigEntry<float> IntervalMin, IntervalMax;
        internal static ConfigEntry<float> SpawnChancePercent, SpawnCheckSeconds;
        internal static ConfigEntry<float> ActiveSeconds;
        internal static ConfigEntry<float> SpawnDistance;
        internal static ConfigEntry<float> CombatDistance, CastRange, CastInterval, CastChance;
        internal static ConfigEntry<int> CastVolleyCount;
        internal static ConfigEntry<bool> AggressiveMode;
        internal static ConfigEntry<float> MoveSpeedFactor, TurnSpeed;
        internal static ConfigEntry<float> RegenPercent;
        internal static ConfigEntry<int> HealthBonus;
        internal static ConfigEntry<bool> RedEyes;
        internal static ConfigEntry<bool> AnnounceWarnings;
        internal static ConfigEntry<bool> DropMagicScroll;
        internal static ConfigEntry<int> ScrollGoldReward;
        internal static ConfigEntry<float> ScrollLifetimeSeconds;

        void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o mod inteiro.");
            KeySpawnNow = Config.Bind("Geral", "SpawnNowKey", new KeyboardShortcut(KeyCode.F12),
                "Tecla que invoca o Nemesis na hora (se ele estiver ativo, bane/some com ele).");
            SpawnChancePercent = Config.Bind("Aparecimento", "SpawnChancePercent", 10f,
                "Chance (%) de o Nemesis aparecer a cada verificacao (10 = raro, padrao). 100 = aparece na primeira verificacao.");
            SpawnCheckSeconds = Config.Bind("Aparecimento", "SpawnCheckSeconds", 30f,
                "Segundos entre verificacoes de aparecimento (a cada ciclo, rola SpawnChancePercent).");
            FirstDelayMin = Config.Bind("Aparecimento", "FirstDelayMinSeconds", 30f,
                "Espera minima antes da PRIMEIRA verificacao apos entrar na partida (tecnica legada; o aparecimento agora e por chance).");
            FirstDelayMax = Config.Bind("Aparecimento", "FirstDelayMaxSeconds", 90f,
                "Espera maxima antes da primeira verificacao (sorteio RNG).");
            IntervalMin = Config.Bind("Aparecimento", "IntervalMinSeconds", 120f,
                "Respiro minimo apos ele sumir/morrer antes de voltar a rolar a chance (segundos).");
            IntervalMax = Config.Bind("Aparecimento", "IntervalMaxSeconds", 300f,
                "Respiro maximo apos ele sumir/morrer (sorteio RNG, segundos).");
            ActiveSeconds = Config.Bind("Aparecimento", "ActiveSeconds", 90f,
                "Quanto tempo o Nemesis fica na fase antes de sumir sozinho (0 = ate morrer ou voce sair da fase).");
            SpawnDistance = Config.Bind("Aparecimento", "SpawnDistanceMeters", 15f,
                "Distancia (m) do jogador onde ele surge (atras/de lado, com visada preferencial).");
            AggressiveMode = Config.Bind("Combate", "AggressiveMode", true,
                "Modo agressivo: rajada de CastVolleyCount magias por cast, persegue sem abrir distancia, mira com erro quase zero e primeiro cast rapido apos aparecer. false = comportamento anterior.");
            CastVolleyCount = Config.Bind("Combate", "CastVolleyCount", 3,
                "Quantas magias de ataque ele dispara em rajada a cada cast (1 = tiro unico antigo).");
            CombatDistance = Config.Bind("Combate", "CombatDistanceMeters", 5f,
                "Distancia de conforto do duelo: ele mantem ~isto do alvo, strafando.");
            CastRange = Config.Bind("Combate", "CastRangeMeters", 42f, "Alcance (m) das magias de ataque dele.");
            CastInterval = Config.Bind("Combate", "CastIntervalSeconds", 1.7f, "Segundos entre rajadas dele.");
            CastChance = Config.Bind("Combate", "CastChancePercent", 95f, "Chance (%) de conjurar a cada intervalo vencido.");
            MoveSpeedFactor = Config.Bind("Combate", "MoveSpeedFactor", 1.18f, "Multiplica a velocidade dele (1.0 = igual ao gato).");
            TurnSpeed = Config.Bind("Combate", "TurnSpeedDegPerSec", 300f, "Velocidade maxima de virada dele (graus/s).");
            RegenPercent = Config.Bind("Combate", "RegenPercentPerSecond", 0.7f,
                "Regen dele (% da vida maxima/segundo) enquanto vivo.");
            HealthBonus = Config.Bind("Combate", "HealthBonus", 60,
                "Vida extra alem da defaultHealth do gato (60 = morre com 160 de vida). 0 = vida normal do gato.");
            RedEyes = Config.Bind("Aparencia", "RedEyes", true,
                "Olhos vermelhos brilhantes sobre o preto (padrao). false = vermelho bem escuro (quase preto, mas ainda visivel).");
            AnnounceWarnings = Config.Bind("Interface", "AnnounceWarnings", true,
                "Mostra avisos em tela ('ele se aproxima...', 'O NEMESIS apareceu!', etc.).");
            DropMagicScroll = Config.Bind("Loot", "DropMagicScrollOnDeath", true,
                "true = ao ser DERROTADO, o Nemesis derruba um Pergaminho de Magia no chao (coletar com Interagir: aprende+conjura uma magia de ataque aleatoria e ganha ouro). Sumir por tempo/F12 nao dropa.");
            ScrollGoldReward = Config.Bind("Loot", "ScrollGoldReward", 75,
                "Ouro (GameLogic.AddMoney) concedido ao pegar o Pergaminho de Magia dele.");
            ScrollLifetimeSeconds = Config.Bind("Loot", "ScrollLifetimeSeconds", 60f,
                "Segundos ate o pergaminho cair no chao sumir sozinho se ninguem pegar (0 = fica ate a troca de cena).");

            var harmony = new Harmony(PluginGuid);
            try
            {
                NemesisPatches.PatchAll(harmony);
                Log.LogInfo("[Nemesis] patches aplicados (ActiveUpdate, UpdateAxis, GetAxis, HitFireball).");
            }
            catch (Exception ex)
            {
                Log.LogError("[Nemesis] falha ao aplicar patches: " + ex);
            }
            Log.LogInfo("[Nemesis] carregado. Clone obscuro com magias de ataque surgindo em intervalos RNG; F12 invoca/bane. Derrotado, derruba um Pergaminho de Magia (loot).");
        }
    }

    // HUD grudado no jogador local (padrao dos outros mods: o OnGUI do
    // plugin para apos a troca de cena; este, nao).
    public class NemesisHudBehaviour : MonoBehaviour
    {
        static Rect _scrollRect = new Rect(0, 0, 560, 380);

        void OnGUI()
        {
            if (!MeowgicNemesisPlugin.Enabled.Value) return;
            int old = GUI.skin.label.fontSize;
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.02f), 13, 22);
            GUI.skin.label.fontSize = fs;
            try
            {
                if (NemesisRuntime.Active)
                {
                    string hp = NemesisRuntime.MaxHp > 0
                        ? "  HP " + Mathf.Max(0, NemesisRuntime.CurrentHp) + "/" + NemesisRuntime.MaxHp
                        : "";
                    var r = new Rect(Screen.width - 300, 10, 290, 36);
                    GUI.Box(r, "NEMESIS" + hp);
                }
                else if (MeowgicNemesisPlugin.AnnounceWarnings.Value && NemesisRuntime.NextSpawnIn > 0f && NemesisRuntime.NextSpawnIn < 20f)
                {
                    var r = new Rect(Screen.width - 340, 10, 330, 36);
                    GUI.Box(r, "Algo se aproxima das sombras... (" + Mathf.CeilToInt(NemesisRuntime.NextSpawnIn) + "s)");
                }
                string t = NemesisRuntime.ToastText;
                if (!string.IsNullOrEmpty(t) && Time.time <= NemesisRuntime.ToastUntil)
                {
                    var tr = new Rect(Screen.width / 2f - 320, Screen.height - 110, 640, 38);
                    GUI.Box(tr, t);
                }
                // banner de vitoria: grande, centralizado, com fade de entrada/saida
                if (NemesisRuntime.VictoryOpen)
                {
                    float left = NemesisRuntime.VictoryUntil - Time.time;
                    if (left <= 0f) NemesisRuntime.VictoryOpen = false;
                    else
                    {
                        float total = 5f;
                        float el = total - left;
                        float aIn = Mathf.Clamp01(el / 0.45f);
                        float aOut = Mathf.Clamp01(left / 0.9f);
                        float alpha = Mathf.Min(aIn, aOut);
                        int big = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.075f), 34, 84);
                        var vs = new GUIStyle(GUI.skin.label)
                        {
                            alignment = TextAnchor.MiddleCenter,
                            fontSize = big,
                            fontStyle = FontStyle.Bold,
                        };
                        vs.normal.textColor = new Color(1f, 0.84f, 0.25f, alpha);
                        var vr = new Rect(Screen.width / 2f - 520, Screen.height * 0.30f, 1040, big + 16);
                        GUI.Label(vr, "VOCÊ VENCEU!", vs);
                        var ss = new GUIStyle(GUI.skin.label)
                        {
                            alignment = TextAnchor.MiddleCenter,
                            fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.026f), 14, 26),
                        };
                        ss.normal.textColor = new Color(1f, 1f, 1f, alpha * 0.92f);
                        string sub = NemesisRuntime.VictorySubText;
                        if (!string.IsNullOrEmpty(sub))
                            GUI.Label(new Rect(Screen.width / 2f - 520, Screen.height * 0.30f + big + 14, 1040, 30), sub, ss);
                    }
                }
                if (!NemesisRuntime.ScrollReaderOpen && !string.IsNullOrEmpty(NemesisRuntime.ScrollHint))
                {
                    // esquerda, fora da barra de mana (baixo-centro)
                    var hr = new Rect(10, Screen.height * 0.70f, 560, 36);
                    GUI.Box(hr, NemesisRuntime.ScrollHint);
                }
                if (NemesisRuntime.ScrollReaderOpen && !string.IsNullOrEmpty(NemesisRuntime.ScrollReaderText))
                {
                    float w = Mathf.Clamp(Screen.width * 0.45f, 380f, 620f);
                    float h = Mathf.Clamp(Screen.height * 0.55f, 300f, 430f);
                    _scrollRect.width = w; _scrollRect.height = h;
                    _scrollRect.x = Mathf.Clamp((Screen.width - w) / 2f, 8, Mathf.Max(8, Screen.width - w - 8));
                    _scrollRect.y = Mathf.Clamp((Screen.height - h) / 2f, 8, Mathf.Max(8, Screen.height - h - 8));
                    int ob = GUI.skin.button.fontSize;
                    int ow = GUI.skin.window.fontSize;
                    var obg = GUI.backgroundColor;
                    GUI.skin.button.fontSize = fs;
                    GUI.skin.window.fontSize = fs + 1;
                    GUI.backgroundColor = new Color(0.82f, 0.74f, 0.92f, 1f); // pergaminho sombrio
                    _scrollRect = GUI.Window(996, _scrollRect, id =>
                    {
                        var st = new GUIStyle(GUI.skin.label) { wordWrap = true };
                        st.normal.textColor = new Color(0.10f, 0.05f, 0.16f);
                        GUILayout.Label(NemesisRuntime.ScrollReaderText, st);
                        GUILayout.Space(6);
                        if (GUILayout.Button("Fechar (Interagir / Esc)", GUILayout.Height(32)))
                            NemesisRuntime.CloseScrollReader();
                        GUI.DragWindow(new Rect(0, 0, 10000, 22));
                    }, "Pergaminho de Magia");
                    GUI.skin.button.fontSize = ob;
                    GUI.skin.window.fontSize = ow;
                    GUI.backgroundColor = obg;
                }
            }
            finally { GUI.skin.label.fontSize = old; }
        }
    }

    // ------------------------------------------------------------------ patches
    internal static class NemesisPatches
    {
        public static void PatchAll(Harmony harmony)
        {
            var cpc = NemesisRuntime.FindType("ControllerPlayerCharacter");
            NemesisRuntime.CpcType = cpc;
            if (cpc == null) throw new Exception("ControllerPlayerCharacter nao encontrado");
            var active = AccessTools.Method(cpc, "ActiveUpdate");
            if (active != null) harmony.Patch(active, postfix: new HarmonyMethod(typeof(NemesisPatches), nameof(ActiveUpdatePostfix)));
            var updAxis = AccessTools.Method(cpc, "UpdateAxis");
            if (updAxis != null) harmony.Patch(updAxis, postfix: new HarmonyMethod(typeof(NemesisPatches), nameof(UpdateAxisPostfix)));
            var getAxis = AccessTools.Method(cpc, "GetAxis");
            if (getAxis != null) harmony.Patch(getAxis, postfix: new HarmonyMethod(typeof(NemesisPatches), nameof(GetAxisPostfix)));
            var admg = AccessTools.Method(cpc, "ADamage");
            if (admg != null) harmony.Patch(admg, prefix: new HarmonyMethod(typeof(NemesisPatches), nameof(CloneADamagePrefix)));
            var hit = AccessTools.Method(cpc, "HitFireball");
            if (hit != null) harmony.Patch(hit, postfix: new HarmonyMethod(typeof(NemesisPatches), nameof(HitFireballPostfix)));
            // ActiveStart do clone chama Inventory.Clear() (singleton global:
            // apaga o inventario do JOGADOR) e Menu.GameUI(true): neutraliza
            // so para o clone (detectado por IsNemesis).
            var invType = NemesisRuntime.FindType("Inventory");
            if (invType != null)
            {
                var clearM = AccessTools.Method(invType, "Clear");
                if (clearM != null) harmony.Patch(clearM, prefix: new HarmonyMethod(typeof(NemesisPatches), nameof(InventoryClearPrefix)));
            }
            var menuType = NemesisRuntime.FindType("Menu");
            if (menuType != null)
            {
                var gameUi = AccessTools.Method(menuType, "GameUI");
                if (gameUi != null) harmony.Patch(gameUi, prefix: new HarmonyMethod(typeof(NemesisPatches), nameof(MenuGameUiPrefix)));
            }
        }

        public static bool InventoryClearPrefix()
        {
            try { return !NemesisRuntime.CloneRecentlySpawned(); } catch { return true; }
        }

        public static bool MenuGameUiPrefix(bool b)
        {
            // Na janela do clone: IGNORA qualquer GameUI (true ou false) -
            // o ActiveStart dele ligaria/desligaria a UI do jogador.
            try { return !NemesisRuntime.CloneRecentlySpawned(); } catch { return true; }
        }

        // Clone nunca morre de queda: bloqueia ADamage com dano de queda
        // (fall damage) so no clone - dano de magia/monstro continua.
        public static bool CloneADamagePrefix(object __instance, int damage)
        {
            try
            {
                if (damage <= 0) return true;
                if (__instance == null || !NemesisRuntime.IsNemesis(__instance)) return true;
                return false;
            }
            catch { return true; }
        }

        static bool _inTick;
        public static void ActiveUpdatePostfix()
        {
            if (_inTick) return;
            if (!MeowgicNemesisPlugin.Enabled.Value) return;
            _inTick = true;
            try { NemesisRuntime.Tick(); }
            catch (Exception ex) { MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] tick erro: " + ex.Message); }
            finally { _inTick = false; }
        }

        public static void UpdateAxisPostfix(object __instance)
        {
            try { NemesisRuntime.ApplyMovement(__instance); } catch { }
        }

        public static void GetAxisPostfix(object __instance, string axis, ref float __result)
        {
            if ((axis == "Mouse X" || axis == "Mouse Y") && NemesisRuntime.IsNemesis(__instance)) __result = 0f;
        }

        public static void HitFireballPostfix(object __instance, object fb)
        {
            try { NemesisRuntime.OnHitFireball(__instance, fb); } catch { }
        }
    }

    // ------------------------------------------------------------------ runtime
    internal static class NemesisRuntime
    {
        public static Type CpcType;
        static Type _charBase, _networkManager, _networkGameObject, _supporterPackType, _activateHatType;
        static MethodInfo _mActivePlayer, _mAllPlayers, _mAllEnemies, _mInstance, _mIsRunningLogic, _mFindPlayer;
        static MethodInfo _mNetInstantiate, _mNetDestroy, _mFireFireball, _mAddHealth, _mHealth, _mAddStamina, _mDamage, _mGetNetworkId, _mHandleJump;
        static MethodInfo _mGetMoney, _mAddMoney, _mRemapKey;
        static FieldInfo _fPlayerPrefab, _fFireballs, _fStamina, _fDefaultHealth, _fUsedSpells;
        static FieldInfo _fMovement, _fActiveAxis, _fTargetAxis, _fTargetRotation, _fPlayerName;
        static FieldInfo _fColor, _fColorStars, _fColorBody, _fColorEye, _fColorSkin, _fColorHat, _fHatVar, _fWandVar, _fSkinSet, _fHandsSetGo;
        static MethodInfo _mSetLayer, _mSetActive;
        static bool _cached;

        static object _localPlayer;
        static Component _nemComp;
        static GameObject _nemGo;
        static int _nemNetId = -1;
        static readonly HashSet<int> _nemIds = new HashSet<int>();
        static readonly HashSet<int> _preSpawnIds = new HashSet<int>();
        static bool _pendingSpawn;
        static float _pendingSince;
        static int _lastTickFrame = -1;
        static string _sceneName = "";
        static float _clock;               // relogio do mod (soma deltaTime; nao zera na troca de cena)
        static float _nextSpawnAt = -1f;   // instante (_clock) do proximo aparecimento
        static float _spawnedAt;
        static bool _warned;
        static Vector2 _axisLocal;
        static float _yawDeg, _nextCast, _nextJump, _nextVisibilitySweep, _regenAccum;
        static float _strafeDir = 1f, _nextStrafeFlip;
        static float _nextSoloFFCheck;
        static bool _soloFFActive;
        static readonly HashSet<int> _compensated = new HashSet<int>(); // hashes "owner:N:fbId" (uniao com o mod solo)

        public static bool Active { get { return _nemComp != null; } }
        public static float NextSpawnIn { get { return _nextSpawnAt > 0f ? _nextSpawnAt - _clock : -1f; } }
        public static int CurrentHp, MaxHp;
        public static string ToastText = "";
        public static float ToastUntil;
        // banner de vitoria (derrota do Nemesis): "VOCÊ VENCEU!"
        public static bool VictoryOpen;
        public static float VictoryUntil;
        static string _victorySub = "";
        public static string VictorySubText { get { return _victorySub; } }

        public static void ShowVictory(string sub)
        {
            VictoryOpen = true;
            VictoryUntil = Time.time + 5f;
            _victorySub = sub ?? "";
            MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] VOCÊ VENCEU! " + _victorySub);
        }

        // ---- loot: Pergaminho de Magia derrubado na derrota dele ----
        class ScrollLoot
        {
            public GameObject Go;
            public float BaseY, Phase, ExpiresAt;
        }
        static ScrollLoot _scrollLoot;
        static Material _matLootParchment, _matLootRed;
        static float _nextRemapRefresh;
        static KeyCode _interactKey = KeyCode.E;
        public static string ScrollHint = "";
        public static bool ScrollReaderOpen;
        public static string ScrollReaderText = "";
        static float _scrollReaderOpenedAt;

        static void Toast(string text, float seconds)
        {
            ToastText = text;
            ToastUntil = Time.time + seconds;
            if (MeowgicNemesisPlugin.AnnounceWarnings.Value)
                MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] " + text);
        }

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
            if (CpcType == null) CpcType = FindType("ControllerPlayerCharacter");
            _charBase = FindType("CharacterBase");
            _networkManager = FindType("com.onlineobject.objectnet.NetworkManager");
            _networkGameObject = FindType("com.onlineobject.objectnet.NetworkGameObject");
            _supporterPackType = FindType("SupporterPack");
            _activateHatType = FindType("FireballActivateHat");
            if (CpcType != null)
            {
                _fFireballs = AccessTools.Field(CpcType, "fireballs");
                _fUsedSpells = AccessTools.Field(CpcType, "usedSpells");
                _fStamina = AccessTools.Field(CpcType, "stamina");
                _fDefaultHealth = AccessTools.Field(CpcType, "defaultHealth");
                _fMovement = AccessTools.Field(CpcType, "MovementAxis");
                _fActiveAxis = AccessTools.Field(CpcType, "ActiveMovementAxis");
                _fTargetAxis = AccessTools.Field(CpcType, "TargetMovementAxis");
                _fTargetRotation = AccessTools.Field(CpcType, "targetRotation");
                _fPlayerName = AccessTools.Field(CpcType, "playerName");
                _fColor = AccessTools.Field(CpcType, "color");
                _fColorStars = AccessTools.Field(CpcType, "colorStars");
                _fColorBody = AccessTools.Field(CpcType, "colorBody");
                _fColorEye = AccessTools.Field(CpcType, "colorEye");
                _fColorSkin = AccessTools.Field(CpcType, "colorSkin");
                _fColorHat = AccessTools.Field(CpcType, "colorHat");
                _fHatVar = AccessTools.Field(CpcType, "hat");
                _fWandVar = AccessTools.Field(CpcType, "wand");
                _fSkinSet = AccessTools.Field(CpcType, "skin");
                _fHandsSetGo = AccessTools.Field(CpcType, "hands");
                _mFireFireball = AccessTools.Method(CpcType, "FireFireball");
                _mAddHealth = AccessTools.Method(CpcType, "AddHealth");
                _mHealth = AccessTools.Method(CpcType, "Health");
                _mAddStamina = AccessTools.Method(CpcType, "AddStamina");
                _mDamage = AccessTools.Method(CpcType, "Damage");
                _mHandleJump = AccessTools.Method(CpcType, "HandleJump");
                _mGetNetworkId = CpcType.GetMethod("GetNetworkId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            if (_charBase != null)
            {
                _mActivePlayer = AccessTools.Method(_charBase, "ActivePlayer");
                _mAllPlayers = AccessTools.Method(_charBase, "AllPlayers");
                _mAllEnemies = AccessTools.Method(_charBase, "AllEnemies");
                _mFindPlayer = AccessTools.Method(_charBase, "Find");
            }
            if (_networkManager != null)
            {
                _mInstance = AccessTools.Method(_networkManager, "Instance");
                _mIsRunningLogic = AccessTools.Method(_networkManager, "IsRunningLogic");
                _fPlayerPrefab = AccessTools.Field(_networkManager, "playerPrefabToSpawn");
            }
            if (_networkGameObject != null)
            {
                foreach (var m in _networkGameObject.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    var ps = m.GetParameters();
                    if (m.Name == "NetworkInstantiate" && ps.Length == 3) _mNetInstantiate = m;
                    if (m.Name == "NetworkDestroy" && ps.Length == 1) _mNetDestroy = m;
                }
            }
            var gl = FindType("GameLogic");
            if (gl != null)
            {
                _mGetMoney = AccessTools.Method(gl, "GetMoney");
                _mAddMoney = AccessTools.Method(gl, "AddMoney");
            }
            var remap = FindType("RemapKeyboardKey");
            if (remap != null) _mRemapKey = AccessTools.Method(remap, "Key", new[] { typeof(string), typeof(KeyCode) });
            var gos = FindType("GameObjectSet");
            if (gos != null)
            {
                _mSetLayer = AccessTools.Method(gos, "Layer");
                _mSetActive = AccessTools.Method(gos, "Active");
            }
            MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] tipos: NM=" + (_networkManager != null) +
                " prefab=" + (_fPlayerPrefab != null) + " NetInst=" + (_mNetInstantiate != null) +
                " FireFireball=" + (_mFireFireball != null) + " Damage=" + (_mDamage != null));
        }

        public static bool IsNemesis(object cpc)
        {
            var comp = cpc as Component;
            return comp != null && _nemIds.Contains(comp.GetInstanceID());
        }

        // Janela do spawn do clone: True entre o NetworkInstantiate e o fim
        // do ActiveStart dele (Inventory.Clear/GameUI neutralizados nela).
        public static bool SpawningClone;
        static float _cloneSpawnAt = -100f;
        public static bool GameUiForcedOffSeen;

        public static bool CloneRecentlySpawned()
        {
            return SpawningClone || (_clock - _cloneSpawnAt) < 3f;
        }

        static object ActivePlayer()
        {
            try { return _mActivePlayer != null ? _mActivePlayer.Invoke(null, null) : null; }
            catch { return null; }
        }

        static object[] AllPlayers()
        {
            try
            {
                var r = _mAllPlayers != null ? _mAllPlayers.Invoke(null, new object[] { false }) : null;
                return r as object[] ?? (r == null ? new object[0] : new[] { r });
            }
            catch { return new object[0]; }
        }

        static object[] AllEnemies()
        {
            try
            {
                var r = _mAllEnemies != null ? _mAllEnemies.Invoke(null, new object[] { false }) : null;
                return r as object[] ?? (r == null ? new object[0] : new[] { r });
            }
            catch { return new object[0]; }
        }

        static Vector3 Pos(object comp)
        {
            return comp != null ? ((Component)comp).transform.position : Vector3.zero;
        }

        static int Hp(object cpc)
        {
            try { return _mHealth != null ? (int)_mHealth.Invoke(cpc, null) : 100; }
            catch { return 100; }
        }

        static bool IsHost(out object nm)
        {
            nm = null;
            try { nm = _mInstance != null ? _mInstance.Invoke(null, null) : null; } catch { }
            if (nm == null) return false;
            try { return _mIsRunningLogic != null && (bool)_mIsRunningLogic.Invoke(nm, null); }
            catch { return false; }
        }

        static float Rng(float min, float max)
        {
            if (max < min) { float t = min; min = max; max = t; }
            return min + UnityEngine.Random.value * Mathf.Max(0f, max - min);
        }

        static void ScheduleNext(float min, float max)
        {
            _nextSpawnAt = _clock + Rng(min, max);
            _warned = false;
            MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] proxima verificacao de aparecimento em ~" +
                Mathf.RoundToInt(_nextSpawnAt - _clock) + "s (chance " +
                MeowgicNemesisPlugin.SpawnChancePercent.Value.ToString("0") + "%).");
        }

        // A cada SpawnCheckSeconds: rola SpawnChancePercent (padrao 10%).
        // Acerto -> aparece; erro -> reagenda a proxima verificacao.
        static bool RollSpawnChance()
        {
            float chance = Mathf.Clamp(MeowgicNemesisPlugin.SpawnChancePercent.Value, 0f, 100f);
            float roll = UnityEngine.Random.value * 100f;
            bool hit = roll < chance;
            MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] verificacao de aparecimento: " +
                roll.ToString("0.0") + "% vs chance " + chance.ToString("0") + "% -> " + (hit ? "APARECE" : "nao desta vez") + ".");
            return hit;
        }

        public static void Tick()
        {
            if (Time.frameCount == _lastTickFrame) return;
            _lastTickFrame = Time.frameCount;
            _clock += Time.deltaTime;
            try { TickInner(); }
            catch (Exception ex) { MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] tick erro: " + ex.Message); }
        }

        static void TickInner()
        {
            Cache();
            if (MeowgicNemesisPlugin.KeySpawnNow.Value.IsDown())
            {
                if (Active) RemoveNemesis("banido (F12)");
                else if (_localPlayer != null) TrySpawn(true);
            }

            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != _sceneName)
            {
                _sceneName = scene;
                ForgetNemesis();
                ClearScrollLoot();
                CloseScrollReader();
                _pendingSpawn = false;
                ScheduleNext(MeowgicNemesisPlugin.FirstDelayMin.Value, MeowgicNemesisPlugin.FirstDelayMax.Value);
                MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] cena '" + scene + "': estado reiniciado, novo sorteio de aparecimento.");
            }

            object p = ActivePlayer();
            if (!ReferenceEquals(p, _localPlayer))
            {
                _localPlayer = p;
                if (p != null) AttachHud(p);
            }
            if (_localPlayer == null) return;

            // Restaura a UI do jogador (orb de mana/itens) 1s apos o spawn do
            // clone: o ActiveStart dele pode ter mexido no Menu.UI global.
            if (_cloneSpawnAt > 0f && _clock - _cloneSpawnAt > 1f && _clock - _cloneSpawnAt < 2f && !GameUiForcedOffSeen)
            {
                GameUiForcedOffSeen = true;
                try
                {
                    var menuType = FindType("Menu");
                    var m = menuType != null ? AccessTools.Method(menuType, "GameUI") : null;
                    m?.Invoke(null, new object[] { true });
                }
                catch { }
            }
            if (_pendingSpawn) TryRegisterPending();

            TickScrollLoot(); // o loot segue no chao mesmo com o Nemesis ja sumido

            if (!Active)
            {
                if (_nextSpawnAt <= 0f) ScheduleNext(MeowgicNemesisPlugin.FirstDelayMin.Value, MeowgicNemesisPlugin.FirstDelayMax.Value);
                float left = _nextSpawnAt - _clock;
                if (left <= 6f && left > 0f && !_warned && MeowgicNemesisPlugin.AnnounceWarnings.Value)
                {
                    _warned = true;
                    Toast("Um gato preto te observa das sombras...", 4f);
                }
                if (left <= 0f)
                {
                    // verificacao vencida: 10% (config) de aparecer; senao, reagenda
                    if (RollSpawnChance()) TrySpawn(false);
                    else ScheduleNext(MeowgicNemesisPlugin.SpawnCheckSeconds.Value, MeowgicNemesisPlugin.SpawnCheckSeconds.Value);
                }
                return;
            }

            // nemesis vivo: ciclo de vida
            if (_nemComp == null) { ForgetNemesis(); ScheduleNext(MeowgicNemesisPlugin.IntervalMin.Value, MeowgicNemesisPlugin.IntervalMax.Value); return; }
            CurrentHp = Hp(_nemComp);
            if (CurrentHp <= 0)
            {
                Vector3 deathPos = Pos(_nemComp);
                ShowVictory("O clone obscuro caiu! Pegue o Pergaminho de Magia que ele derrubou.");
                RemoveNemesis("derrotado em combate");
                DropScrollAt(deathPos);
                return;
            }
            float life = MeowgicNemesisPlugin.ActiveSeconds.Value;
            if (life > 0f && _clock - _spawnedAt >= life) { RemoveNemesis("sumiu nas sombras"); return; }

            // recuperacao (so quando realmente no vazio; com cooldown e log
            // estrangulado - antes disparava todo frame e spammava o log)
            {
                Vector3 np = Pos(_nemComp);
                Vector3 pp = Pos(_localPlayer);
                bool inVoid = np.y < pp.y - 12f;
                if (!inVoid)
                {
                    var flat = np - pp; flat.y = 0;
                    RaycastHit gh;
                    bool hasGround = Physics.Raycast(np + Vector3.up * 1.5f, Vector3.down, out gh, 4f);
                    inVoid = flat.magnitude > 110f && !hasGround;
                }
                if (inVoid && _clock >= _nextRescueAt)
                {
                    _nextRescueAt = _clock + 2f;
                    Vector3 fwd = ((Component)_localPlayer).transform.forward; fwd.y = 0;
                    if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                    _nemComp.transform.position = PickSpawnPos(pp, fwd.normalized);
                    if (_clock >= _nextRescueLogAt)
                    {
                        _nextRescueLogAt = _clock + 10f;
                        MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] reposicionado com chao validado (estava no vazio).");
                    }
                }
            }
            ForceVisible(_nemComp, false); // skin na layer 0 (barato; maos so no spawn)
            Think();
            Regen();
            if (_clock >= _nextVisibilitySweep)
            {
                _nextVisibilitySweep = _clock + 3f;
                ForceVisible(_nemComp, true);
            }
        }

        // ---------------- loot: Pergaminho de Magia ----------------
        static Material MakeLootMat(Color c)
        {
            try
            {
                var sh = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse");
                if (sh != null) { var m = new Material(sh); m.color = c; return m; }
            }
            catch { }
            return null;
        }

        static GameObject BuildScrollVisualLoot()
        {
            if (_matLootParchment == null) _matLootParchment = MakeLootMat(new Color(0.30f, 0.18f, 0.42f)); // pergaminho roxo-negro do Nemesis
            if (_matLootRed == null) _matLootRed = MakeLootMat(new Color(0.72f, 0.10f, 0.10f));
            var root = new GameObject("PergaminhoDeMagia");
            var roll = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var rc = roll.GetComponent<Collider>();
            if (rc != null) UnityEngine.Object.Destroy(rc);
            roll.transform.SetParent(root.transform, false);
            roll.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            roll.transform.localScale = new Vector3(0.10f, 0.32f, 0.10f);
            var rm = roll.GetComponent<Renderer>();
            if (rm != null && _matLootParchment != null) rm.sharedMaterial = _matLootParchment;
            var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var bc = band.GetComponent<Collider>();
            if (bc != null) UnityEngine.Object.Destroy(bc);
            band.transform.SetParent(root.transform, false);
            band.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            band.transform.localScale = new Vector3(0.115f, 0.06f, 0.115f);
            var bm = band.GetComponent<Renderer>();
            if (bm != null && _matLootRed != null) bm.sharedMaterial = _matLootRed;
            var lightGo = new GameObject("BrilhoSombrio");
            lightGo.transform.SetParent(root.transform, false);
            var li = lightGo.AddComponent<Light>();
            li.type = LightType.Point;
            li.color = new Color(0.75f, 0.35f, 1f);
            li.intensity = 1.1f;
            li.range = 6f;
            li.shadows = LightShadows.None;
            return root;
        }

        static void ClearScrollLoot()
        {
            if (_scrollLoot != null && _scrollLoot.Go != null) UnityEngine.Object.Destroy(_scrollLoot.Go);
            _scrollLoot = null;
            ScrollHint = "";
        }

        static void DropScrollAt(Vector3 deathPos)
        {
            try
            {
                if (!MeowgicNemesisPlugin.DropMagicScroll.Value) return;
                ClearScrollLoot();
                Vector3 at = deathPos + Vector3.up * 1.0f;
                RaycastHit hit;
                if (Physics.Raycast(deathPos + Vector3.up * 6f, Vector3.down, out hit, 15f))
                    at = hit.point + Vector3.up * 1.0f;
                var go = BuildScrollVisualLoot();
                go.transform.position = at;
                go.transform.rotation = Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0);
                float life = MeowgicNemesisPlugin.ScrollLifetimeSeconds.Value;
                _scrollLoot = new ScrollLoot
                {
                    Go = go,
                    BaseY = at.y,
                    Phase = UnityEngine.Random.Range(0f, 6.28f),
                    ExpiresAt = life > 0f ? _clock + life : float.MaxValue,
                };
                Toast("O Nemesis derrubou um Pergaminho de Magia!", 5f);
                MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] LOOT: Pergaminho de Magia derrubado em " + at + " (pegar com Interagir).");
            }
            catch (Exception ex) { MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] drop do pergaminho falhou: " + ex.Message); }
        }

        static KeyCode InteractKeyCodeLoot()
        {
            if (_mRemapKey != null && _clock >= _nextRemapRefresh)
            {
                _nextRemapRefresh = _clock + 1.5f;
                try
                {
                    var r = _mRemapKey.Invoke(null, new object[] { "KeyInteract", KeyCode.E });
                    if (r is KeyCode kc && kc != KeyCode.None) _interactKey = kc;
                }
                catch { }
            }
            return _interactKey;
        }

        static bool InteractPressedLoot()
        {
            try { return UnityEngine.Input.GetKeyDown(InteractKeyCodeLoot()); } catch { return false; }
        }

        public static void CloseScrollReader()
        {
            ScrollReaderOpen = false;
            ScrollReaderText = "";
        }

        static void TickScrollLoot()
        {
            ScrollHint = "";
            if (ScrollReaderOpen)
            {
                bool esc = false;
                try { esc = UnityEngine.Input.GetKeyDown(KeyCode.Escape); } catch { }
                if (esc || (InteractPressedLoot() && Time.time - _scrollReaderOpenedAt > 0.3f))
                    CloseScrollReader();
                return;
            }
            if (_scrollLoot == null) return;
            if (_scrollLoot.Go == null) { _scrollLoot = null; return; }
            if (_clock >= _scrollLoot.ExpiresAt)
            {
                MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] o Pergaminho de Magia se desfez em cinzas (ninguem pegou).");
                ClearScrollLoot();
                return;
            }
            var t = _scrollLoot.Go.transform;
            t.position = new Vector3(t.position.x, _scrollLoot.BaseY + Mathf.Sin(_clock * 1.6f + _scrollLoot.Phase) * 0.15f, t.position.z);
            t.Rotate(0f, 30f * Time.deltaTime, 0f);
            if (_localPlayer == null) return;
            float d = Vector3.Distance(Pos(_localPlayer), t.position);
            if (d <= 2.8f)
            {
                ScrollHint = "Interagir (E / X): pegar o Pergaminho de Magia do Nemesis";
                if (InteractPressedLoot()) PickupScroll();
            }
        }

        static void PickupScroll()
        {
            try
            {
                ClearScrollLoot();
                int gold = Mathf.Max(0, MeowgicNemesisPlugin.ScrollGoldReward.Value);
                if (gold > 0)
                {
                    try { _mAddMoney?.Invoke(null, new object[] { gold }); } catch { }
                }

                // magia de ataque aleatoria do jogador (mesmo filtro do cast dele)
                int chosenIdx = -1;
                object chosen = null;
                var arr = _fFireballs != null ? _fFireballs.GetValue(_localPlayer) as Array : null;
                if (arr != null && arr.Length > 0)
                {
                    var atk = new List<int>();
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var fb = arr.GetValue(i); if (fb == null) continue;
                        if (_supporterPackType != null && ((Component)fb).GetComponent(_supporterPackType) != null) continue;
                        if (_activateHatType != null && ((Component)fb).GetComponent(_activateHatType) != null) continue;
                        if (FireballInt(fb, "damage", 0) <= 0) continue;
                        atk.Add(i);
                    }
                    if (atk.Count == 0) for (int i = 0; i < arr.Length; i++) if (arr.GetValue(i) != null) atk.Add(i);
                    if (atk.Count > 0)
                    {
                        chosenIdx = atk[UnityEngine.Random.Range(0, atk.Count)];
                        chosen = arr.GetValue(chosenIdx);
                    }
                }
                string spellName = chosen != null ? (FireballStr(chosen, "spell") ?? "?") : "?";

                // aprende: entra no usedSpells (progresso/coletadas do jogo)
                if (chosen != null && _fUsedSpells != null && !string.IsNullOrEmpty(spellName))
                {
                    try
                    {
                        object listObj = _fUsedSpells.GetValue(_localPlayer);
                        string up = spellName.ToUpperInvariant();
                        var ls = listObj as List<string>;
                        if (ls != null) { if (!ls.Contains(up)) ls.Add(up); }
                        else if (listObj != null)
                        {
                            var add = listObj.GetType().GetMethod("Add");
                            var contains = listObj.GetType().GetMethod("Contains");
                            bool has = contains != null && (bool)contains.Invoke(listObj, new object[] { up });
                            if (!has) add?.Invoke(listObj, new object[] { up });
                        }
                    }
                    catch { }
                }

                // conjura na hora: no inimigo mais perto, ou para frente
                if (chosen != null && chosenIdx >= 0)
                {
                    try
                    {
                        int owner = _mGetNetworkId != null ? (int)_mGetNetworkId.Invoke(_localPlayer, null) : 0;
                        Vector3 pp = Pos(_localPlayer);
                        Vector3 fwd = ((Component)_localPlayer).transform.forward;
                        Vector3 spawnPos = pp + Vector3.up * 1.2f + fwd * 0.5f;
                        object best = PickEnemyTarget(pp);
                        Vector3 dir;
                        if (best != null && Vector3.Distance(pp, Pos(best)) <= 40f)
                            dir = (Pos(best) + Vector3.up * 0.5f - spawnPos).normalized;
                        else
                            dir = (fwd + Vector3.up * 0.15f).normalized;
                        _mFireFireball?.Invoke(_localPlayer, new object[] { owner, chosenIdx, spawnPos, dir });
                        int cost = FireballInt(chosen, "stamina", 0);
                        if (cost > 0) _mAddStamina?.Invoke(_localPlayer, new object[] { -cost });
                    }
                    catch (Exception ex) { MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] conjurar a magia do pergaminho falhou: " + ex.Message); }
                }

                ScrollReaderText =
                    "Uma pagina arrancada do grimorio do Nemesis, ainda morna.\n\n" +
                    "\"Roubei o suficiente para ser temido. Deixo esta pagina para quem me derrubou: magias nao se herdam, se tomam.\"\n\n" +
                    "Magia aprendida e conjurada: " + spellName + "\n" +
                    "Ouro encontrado: +" + gold + "\n\n" +
                    "Interagir ou Esc fecha.";
                ScrollReaderOpen = true;
                _scrollReaderOpenedAt = Time.time;
                Toast("Pergaminho de Magia! +" + gold + " de ouro — magia: " + spellName, 5f);
                MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] LOOT pego: magia '" + spellName + "' aprendida+conjurada, +" + gold + " de ouro.");
            }
            catch (Exception ex)
            {
                MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] pegar pergaminho falhou: " + ex.Message);
            }
        }

        static void AttachHud(object player)
        {
            try
            {
                var comp = (Component)player;
                if (comp.GetComponent<NemesisHudBehaviour>() == null)
                    comp.gameObject.AddComponent<NemesisHudBehaviour>();
            }
            catch { }
        }

        static void ForgetNemesis()
        {
            _nemComp = null; _nemGo = null; _nemNetId = -1;
            _nemIds.Clear();
            _handsDisabled = false;
            MaxHp = 0; CurrentHp = 0;
        }

        static void RemoveNemesis(string reason)
        {
            var go = _nemGo;
            Toast("O Nemesis " + reason + ".", 5f);
            ForgetNemesis();
            _pendingSpawn = false;
            try { if (go != null) _mNetDestroy?.Invoke(null, new object[] { go }); }
            catch { try { if (go != null) UnityEngine.Object.Destroy(go); } catch { } }
            ScheduleNext(MeowgicNemesisPlugin.IntervalMin.Value, MeowgicNemesisPlugin.IntervalMax.Value);
        }

        static float _nextRescueAt, _nextRescueLogAt;

        // Ponto de spawn/resgate COM CHAO na altura do jogador. A versao
        // anterior raycastava 30m para baixo atras do jogador: em tile
        // flutuante isso ou nao achava nada (fallback no vazio -> caia para
        // sempre, 3.9k reposicionamentos no log) ou achava um piso bem mais
        // abaixo. Agora: mesma altura do jogador, chao a ate 2,5m abaixo,
        // sem capsula dentro de parede. Fallback provado dos bots: ao lado.
        static Vector3 PickSpawnPos(Vector3 playerPos, Vector3 playerFwd)
        {
            float dist = Mathf.Clamp(MeowgicNemesisPlugin.SpawnDistance.Value, 3f, 12f);
            float baseYaw = Mathf.Atan2(playerFwd.x, playerFwd.z) * Mathf.Rad2Deg;
            float[] yawOff = { 180f, 150f, 210f, 120f, 240f, 90f, 270f, 60f, 300f, 0f };
            float[] dists = { dist, dist, dist, 6f, 6f, 5f, 5f, 4f, 4f, 3f };
            for (int i = 0; i < yawOff.Length; i++)
            {
                float yaw = baseYaw + yawOff[i] + (i < 5 ? UnityEngine.Random.Range(-15f, 15f) : 0f);
                var dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                Vector3 cand = playerPos + dir * dists[i];
                cand.y = playerPos.y;
                RaycastHit hit;
                if (!Physics.Raycast(cand + Vector3.up * 3f, Vector3.down, out hit, 6f)) continue;
                if (Mathf.Abs(hit.point.y - playerPos.y) > 2.5f) continue; // chao de outro andar/void
                Vector3 pt = hit.point + Vector3.up * 1.0f;
                if (Physics.CheckCapsule(pt, pt + Vector3.up * 1.2f, 0.35f)) continue;
                return pt;
            }
            // ultimo recurso (mesmo ponto dos bots, sempre no chao do jogador)
            Vector3 side = new Vector3(-playerFwd.z, 0f, playerFwd.x).normalized;
            Vector3 fb = playerPos + side * 2.5f + Vector3.up * 1.0f;
            RaycastHit fh;
            if (Physics.Raycast(playerPos + side * 2.5f + Vector3.up * 3f, Vector3.down, out fh, 6f)
                && Mathf.Abs(fh.point.y - playerPos.y) <= 2.5f)
                return fh.point + Vector3.up * 1.0f;
            return fb;
        }

        static bool TrySpawn(bool manual)
        {
            Cache();
            object nm;
            if (!IsHost(out nm))
            {
                if (manual) Toast("Entre numa partida (solo como host) para invocar o Nemesis.", 4f);
                MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] NetworkManager nao esta como host/servidor - sem spawn.");
                if (!manual) _nextSpawnAt = _clock + 10f; // retry do spawn ja sorteado (nao rola a chance de novo)
                return false;
            }
            GameObject prefab = null;
            try { prefab = _fPlayerPrefab != null ? _fPlayerPrefab.GetValue(nm) as GameObject : null; } catch { }
            if (prefab == null && _localPlayer != null) prefab = ((Component)_localPlayer).gameObject;
            if (prefab == null) return false;

            Vector3 lp = Pos(_localPlayer);
            Vector3 fwd = ((Component)_localPlayer).transform.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 pos = PickSpawnPos(lp, fwd.normalized);

            _preSpawnIds.Clear();
            foreach (var cand in AllPlayers())
                if (cand != null) _preSpawnIds.Add(((Component)cand).gameObject.GetInstanceID());

            bool ok = false;
            SpawningClone = true; // janela do ActiveStart do clone (Inventory/GameUI)
            try { ok = _mNetInstantiate != null && (bool)_mNetInstantiate.Invoke(null, new object[] { prefab, pos, Quaternion.identity }); }
            catch (Exception ex) { MeowgicNemesisPlugin.Log.LogError("[Nemesis] NetworkInstantiate falhou: " + ex.Message); }
            finally { SpawningClone = false; _cloneSpawnAt = _clock; GameUiForcedOffSeen = false; }
            if (!ok)
            {
                MeowgicNemesisPlugin.Log.LogError("[Nemesis] nao consegui spawnar o Nemesis.");
                if (!manual) _nextSpawnAt = _clock + 15f;
                return false;
            }
            _pendingSpawn = true;
            _pendingSince = _clock;
            return true;
        }

        static void TryRegisterPending()
        {
            if (_clock - _pendingSince > 6f) { _pendingSpawn = false; return; } // desistiu (spawn nao vingou)
            foreach (var cand in AllPlayers())
            {
                if (cand == null || ReferenceEquals(cand, _localPlayer)) continue;
                var comp = (Component)cand;
                if (_preSpawnIds.Contains(comp.gameObject.GetInstanceID())) continue;
                RegisterNemesis(comp);
                _pendingSpawn = false;
                return;
            }
        }

        // ---- visibilidade (mesma tecnica do mod-bots) ----
        static bool _handsDisabled;

        static int ForceVisible(Component cpc, bool sweep)
        {
            int fixed15 = 0;
            try
            {
                if (cpc == null) return 0;
                object skin = _fSkinSet != null ? _fSkinSet.GetValue(cpc) : null;
                if (skin != null && _mSetLayer != null) _mSetLayer.Invoke(skin, new object[] { 0 });
                // MAOS desligadas UMA vez so no spawn: chamar Active(false)
                // todo frame forca o jogo a religar/recalcular as maos (e o
                // item na mao) sem parar -> hitch/slowdown ao aparecer.
                if (!_handsDisabled)
                {
                    object hands0 = _fHandsSetGo != null ? _fHandsSetGo.GetValue(cpc) : null;
                    if (hands0 != null && _mSetActive != null) _mSetActive.Invoke(hands0, new object[] { false });
                    _handsDisabled = true;
                }
                if (!sweep) return 0;
                object hands = _fHandsSetGo != null ? _fHandsSetGo.GetValue(cpc) : null;
                var handIds = new HashSet<int>();
                if (hands != null)
                {
                    var lst = hands.GetType().GetField("list", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(hands) as GameObject[];
                    if (lst != null) foreach (var g in lst) if (g != null) handIds.Add(g.GetInstanceID());
                }
                // Varredura LIMITADA aos GameObjects da skin (lista do
                // GameObjectSet), nunca GetComponentsInChildren do prefab
                // inteiro - varrer a hierarquia toda a cada 1s era o outro
                // hitch. O frame barato (skin.Layer(0)) cobre o resto.
                GameObject[] skinList = null;
                if (skin != null)
                {
                    try { skinList = skin.GetType().GetField("list", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(skin) as GameObject[]; } catch { }
                }
                if (skinList != null)
                {
                    foreach (var go in skinList)
                    {
                        if (go == null) continue;
                        if (handIds.Contains(go.GetInstanceID())) continue;
                        if (go.layer != 15) continue;
                        go.layer = 0;
                        fixed15++;
                    }
                }
            }
            catch { }
            return fixed15;
        }

        static void SetNetVar(FieldInfo f, object inst, object value)
        {
            try
            {
                if (f == null || value == null) return;
                object nv = f.GetValue(inst);
                if (nv == null) return;
                var m = nv.GetType().GetMethod("SetValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var ps = m != null ? m.GetParameters() : null;
                if (m != null && ps.Length == 1) m.Invoke(nv, new object[] { value });
            }
            catch { }
        }

        static object GetNetVar(FieldInfo f, object inst)
        {
            try
            {
                if (f == null) return null;
                object nv = f.GetValue(inst);
                if (nv == null) return null;
                foreach (var m in nv.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (m.Name == "GetValue" && m.GetParameters().Length == 0 && m.ReturnType != typeof(void))
                        return m.Invoke(nv, null);
            }
            catch { }
            return null;
        }

        static void RegisterNemesis(Component cpc)
        {
            _nemComp = cpc;
            _nemGo = cpc.gameObject;
            _nemIds.Add(cpc.gameObject.GetInstanceID());
            _nemIds.Add(cpc.GetInstanceID());
            try { _nemNetId = _mGetNetworkId != null ? (int)_mGetNetworkId.Invoke(cpc, null) : -1; } catch { }
            foreach (var cam in cpc.GetComponentsInChildren<Camera>(true)) cam.enabled = false;
            foreach (var lis in cpc.GetComponentsInChildren<AudioListener>(true)) lis.enabled = false;
            int skinBefore = -1;
            try
            {
                object sk0 = _fSkinSet != null ? _fSkinSet.GetValue(cpc) : null;
                var l0 = sk0 != null ? sk0.GetType().GetField("list", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(sk0) as GameObject[] : null;
                if (l0 != null && l0.Length > 0 && l0[0] != null) skinBefore = l0[0].layer;
            }
            catch { }
            int fixedN = ForceVisible(cpc, true);
            _nextVisibilitySweep = _clock + 1f;
            try
            {
                object sk1 = _fSkinSet != null ? _fSkinSet.GetValue(cpc) : null;
                var l1 = sk1 != null ? sk1.GetType().GetField("list", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(sk1) as GameObject[] : null;
                int skinAfter = (l1 != null && l1.Length > 0 && l1[0] != null) ? l1[0].layer : -1;
                MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] visibilidade: skin layer " + skinBefore + " -> " + skinAfter +
                    " (renderers corrigidos da layer 15: " + fixedN + ").");
            }
            catch { }
            // brilho sombrio grudado nele: sem isso o gato preto some no escuro
            try
            {
                var lg = new GameObject("NemesisGlow");
                lg.transform.SetParent(cpc.transform, false);
                lg.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                var li = lg.AddComponent<Light>();
                li.type = LightType.Point;
                li.color = new Color(0.72f, 0.30f, 1f);
                li.intensity = 1.5f;
                li.range = 8f;
                li.shadows = LightShadows.None;
            }
            catch { }

            // clone do gato principal: copia SO a pele (colorSkin, sem FX de
            // mao). NUNCA copiar wand/hat/colorHat: o SetValue dispara
            // MagicWand.Set + FX na mao e pode reparentar o item segurado
            // do jogador (item bugado na mao + hitch ao spawnar).
            // As cores (color/colorStars/colorBody/colorEye) tambem NAO sao
            // copiadas do jogador: o ActiveStart do clone ja as pega do
            // PlayerCustomization global, e regrava-las via SetValue
            // disparava UpdateVariables em rede ("marcador de vida" bugado:
            // o UpdateVariables recalcula a partir do global). Pintamos
            // apenas o clone, uma vez, aqui no registro.
            try
            {
                SetNetVar(_fColorSkin, cpc, GetNetVar(_fColorSkin, _localPlayer));
            }
            catch { }
            // ...e depois pinta TUDO de obscuro (pelagem, manchas/corpo, estrelas e olhos).
            // Preto puro (0,0,0) sumia no escuro das fases: usamos pretos
            // muito escuros mas legiveis + olhos vermelhos visiveis.
            Color eye = MeowgicNemesisPlugin.RedEyes.Value
                ? new Color(1f, 0.12f, 0.12f)
                : new Color(0.32f, 0.04f, 0.04f);
            SetNetVar(_fColor, cpc, new Color(0.020f, 0.015f, 0.032f));
            SetNetVar(_fColorStars, cpc, new Color(0.10f, 0.06f, 0.17f));
            SetNetVar(_fColorBody, cpc, new Color(0.045f, 0.030f, 0.075f));
            SetNetVar(_fColorEye, cpc, eye);

            try
            {
                if (_fPlayerName != null)
                {
                    var tn = _fPlayerName.GetValue(cpc);
                    var prop = tn != null ? tn.GetType().GetProperty("text") : null;
                    prop?.SetValue(tn, "NEMESIS", null);
                    var colp = tn != null ? tn.GetType().GetProperty("color") : null;
                    colp?.SetValue(tn, new Color(1f, 0.35f, 0.35f), null);
                }
            }
            catch { }

            // vida: default do gato + bonus configurado
            int def = 100;
            try { if (_fDefaultHealth != null) { int d = (int)_fDefaultHealth.GetValue(cpc); if (d > 0) def = d; } } catch { }
            MaxHp = def + Mathf.Max(0, MeowgicNemesisPlugin.HealthBonus.Value);
            try { if (_fDefaultHealth != null) _fDefaultHealth.SetValue(cpc, MaxHp); } catch { }
            int bonus = MaxHp - def;
            if (bonus > 0) { try { _mAddHealth?.Invoke(cpc, new object[] { bonus }); } catch { } }
            CurrentHp = Hp(cpc);

            Vector3 toPlayer = Pos(_localPlayer) - Pos(cpc); toPlayer.y = 0;
            _yawDeg = toPlayer.sqrMagnitude > 0.01f ? Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg : 0f;
            _spawnedAt = _clock;
            _nextCast = _clock + (MeowgicNemesisPlugin.AggressiveMode.Value ? 0.7f : 1.6f); // tempo de aparecer antes do primeiro cast
            _regenAccum = 0f;
            _strafeDir = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            _nextStrafeFlip = _clock + 2f;
            Toast("O NEMESIS apareceu! (clone obscuro - magias de ataque)", 5f);
            MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] spawnado: clone obscuro do gato (id rede " + _nemNetId +
                ", vida " + CurrentHp + "/" + MaxHp + "). F12 bane; ele some sozinho apos " +
                MeowgicNemesisPlugin.ActiveSeconds.Value + "s se nao for derrotado.");
        }

        // ---- IA ----
        static float TurnToward(float current, float targetYaw)
        {
            float delta = Mathf.DeltaAngle(current, targetYaw);
            float maxStep = MeowgicNemesisPlugin.TurnSpeed.Value * Time.deltaTime;
            return current + Mathf.Clamp(delta, -maxStep, maxStep);
        }

        static object PickEnemyTarget(Vector3 myPos)
        {
            object best = null; float bestD = float.MaxValue;
            foreach (var e in AllEnemies())
            {
                if (e == null) continue;
                float d = Vector3.Distance(myPos, Pos(e));
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        static bool HasLineOfSight(object fromComp, object target)
        {
            try
            {
                Vector3 from = Pos(fromComp) + Vector3.up * 1.0f;
                Vector3 to = Pos(target) + Vector3.up * 0.5f;
                Vector3 d = to - from;
                float dist = d.magnitude;
                if (dist < 0.1f) return true;
                RaycastHit hit;
                if (!Physics.Raycast(from, d.normalized, out hit, dist)) return true;
                Transform tt = ((Component)target).transform;
                for (Transform t = hit.transform; t != null; t = t.parent)
                    if (t == tt) return true;
                return false;
            }
            catch { return true; }
        }

        static void Think()
        {
            Vector3 myPos = Pos(_nemComp);
            Vector3 playerPos = Pos(_localPlayer);
            bool playerAlive = Hp(_localPlayer) > 0;
            float distPlayer = Vector3.Distance(myPos, playerPos);

            bool aggressive = MeowgicNemesisPlugin.AggressiveMode.Value;
            object target = null;
            Vector3 targetPos;
            bool targetIsPlayer = false;
            float chaseRange = MeowgicNemesisPlugin.CastRange.Value * (aggressive ? 3f : 1.6f);
            if (playerAlive && distPlayer <= chaseRange)
            {
                target = _localPlayer; targetPos = playerPos; targetIsPlayer = true;
            }
            else
            {
                target = PickEnemyTarget(myPos);
                targetPos = target != null ? Pos(target) : playerPos;
            }

            Vector3 toT = targetPos - myPos; toT.y = 0;
            float dist = toT.magnitude;
            float wantYaw = toT.sqrMagnitude > 0.01f ? Mathf.Atan2(toT.x, toT.z) * Mathf.Rad2Deg : _yawDeg;
            _yawDeg = TurnToward(_yawDeg, wantYaw);

            float preferred = MeowgicNemesisPlugin.CombatDistance.Value;
            if (_clock >= _nextStrafeFlip)
            {
                _strafeDir = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                _nextStrafeFlip = _clock + UnityEngine.Random.Range(1.2f, 3f);
            }
            float radial = Mathf.Clamp((dist - preferred) * 0.3f, -0.7f, 1f);
            Vector2 axis = new Vector2(_strafeDir * 0.55f, radial) * MeowgicNemesisPlugin.MoveSpeedFactor.Value;
            // agressivo: cola no alvo (sem abrir distancia); longe: corre pra cima
            if (!targetIsPlayer || dist > preferred + 18f || (aggressive && targetIsPlayer && dist > preferred + 2.5f))
                axis = new Vector2(0f, 1f) * MeowgicNemesisPlugin.MoveSpeedFactor.Value;
            if (axis.magnitude > 1f) axis = axis.normalized;
            _axisLocal = axis;

            // nao cai de plataforma: se nao ha chao logo a frente, para.
            if (dist > 1.5f && axis.y > 0.1f)
            {
                Vector3 fwd = Quaternion.Euler(0, _yawDeg, 0) * Vector3.forward;
                Vector3 ahead = myPos + fwd * 1.3f + Vector3.up * 1.0f;
                if (!Physics.Raycast(ahead, Vector3.down, 3f))
                    _axisLocal = new Vector2(_axisLocal.x * 0.5f, 0f);
                else
                    JumpCheck(myPos, fwd);
            }

            if (target != null && _clock >= _nextCast)
            {
                _nextCast = _clock + MeowgicNemesisPlugin.CastInterval.Value * (0.8f + UnityEngine.Random.value * 0.4f);
                if (UnityEngine.Random.value * 100f < MeowgicNemesisPlugin.CastChance.Value
                    && dist <= MeowgicNemesisPlugin.CastRange.Value)
                {
                    if (HasLineOfSight(_nemComp, target)) CastAt(target, targetIsPlayer);
                }
            }
        }

        static void JumpCheck(Vector3 myPos, Vector3 fwd)
        {
            if (_clock < _nextJump) return;
            if (!Physics.Raycast(myPos + Vector3.up * 0.5f, fwd, 1.2f)) return;
            _nextJump = _clock + 1f;
            try { _mHandleJump?.Invoke(_nemComp, new object[] { true }); } catch { }
        }

        static int FireballInt(object fb, string field, int fallback)
        {
            try
            {
                var f = fb.GetType().GetField(field);
                if (f != null) return (int)f.GetValue(fb);
            }
            catch { }
            return fallback;
        }

        static string FireballStr(object fb, string field)
        {
            try
            {
                var f = fb.GetType().GetField(field);
                if (f != null) return f.GetValue(fb) as string;
            }
            catch { }
            return null;
        }

        static void CastAt(object target, bool targetIsPlayer)
        {
            try
            {
                var arr = _fFireballs != null ? _fFireballs.GetValue(_nemComp) as Array : null;
                if (arr == null || arr.Length == 0 || _nemComp == null) return;
                float stamina = 999f;
                if (_fStamina != null) { try { stamina = (float)_fStamina.GetValue(_nemComp); } catch { } }

                // SO magia de ataque: dano > 0, sem chapeu cosmetico, sem DLC.
                var candidates = new List<int>();
                for (int i = 0; i < arr.Length; i++)
                {
                    var fb = arr.GetValue(i); if (fb == null) continue;
                    if (_supporterPackType != null && ((Component)fb).GetComponent(_supporterPackType) != null) continue;
                    if (_activateHatType != null && ((Component)fb).GetComponent(_activateHatType) != null) continue;
                    int dmg = FireballInt(fb, "damage", 0);
                    if (dmg <= 0) continue; // cura (-5) e suporte ficam de fora
                    int cost = FireballInt(fb, "stamina", 0);
                    if (stamina >= cost) candidates.Add(i);
                }
                if (candidates.Count == 0) return;
                int owner = _nemNetId;
                if (owner < 0 && _mGetNetworkId != null)
                {
                    try { owner = (int)_mGetNetworkId.Invoke(_nemComp, null); _nemNetId = owner; } catch { }
                }
                bool aggr = MeowgicNemesisPlugin.AggressiveMode.Value;
                int volley = aggr ? Mathf.Clamp(MeowgicNemesisPlugin.CastVolleyCount.Value, 1, 6) : 1;
                float aimErr = aggr ? 0.6f : 2f;
                Vector3 spawnBase = Pos(_nemComp) + Vector3.up * 1.2f + Quaternion.Euler(0, _yawDeg, 0) * Vector3.forward * 0.5f;
                Vector3 aimPos = Pos(target) + Vector3.up * 0.5f;
                for (int v = 0; v < volley; v++)
                {
                    // stamina fresca a cada tiro da rajada (pode encurtar a rajada)
                    if (_fStamina != null) { try { stamina = (float)_fStamina.GetValue(_nemComp); } catch { } }
                    int idx = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                    var chosen = arr.GetValue(idx);
                    int cost2 = FireballInt(chosen, "stamina", 0);
                    if (stamina < cost2) break;
                    Vector3 spawnPos = spawnBase + Vector3.up * (v * 0.05f);
                    Vector3 dir = (aimPos - spawnPos).normalized;
                    float errYaw = UnityEngine.Random.Range(-1f, 1f) * aimErr;
                    float errPitch = UnityEngine.Random.Range(-1f, 1f) * aimErr * 0.5f;
                    dir = Quaternion.Euler(errPitch, errYaw, 0f) * dir;
                    _mFireFireball?.Invoke(_nemComp, new object[] { owner, idx, spawnPos, dir });
                    if (cost2 > 0) _mAddStamina?.Invoke(_nemComp, new object[] { -cost2 });
                    MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] conjurou '" + (FireballStr(chosen, "spell") ?? "?") +
                        "' (dano " + FireballInt(chosen, "damage", 0) + ") " + (targetIsPlayer ? "em voce" : "num inimigo") +
                        (volley > 1 ? " (rajada " + (v + 1) + "/" + volley + ")" : "") + ".");
                }
            }
            catch (Exception ex)
            {
                MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] cast falhou: " + ex.Message);
            }
        }

        static void Regen()
        {
            try
            {
                if (MaxHp <= 0) return;
                int hp = Hp(_nemComp);
                if (hp > 0 && hp < MaxHp)
                {
                    _regenAccum += Time.deltaTime * MaxHp * MeowgicNemesisPlugin.RegenPercent.Value / 100f;
                    int add = (int)_regenAccum;
                    if (add >= 1) { _regenAccum -= add; _mAddHealth?.Invoke(_nemComp, new object[] { add }); }
                }
                else _regenAccum = 0f;
            }
            catch { }
        }

        public static void ApplyMovement(object cpc)
        {
            if (cpc == null || !IsNemesis(cpc)) return;
            if (_nemComp == null || !ReferenceEquals(cpc, _nemComp)) return;
            if (_fMovement != null) _fMovement.SetValue(cpc, _axisLocal);
            if (_fActiveAxis != null) _fActiveAxis.SetValue(cpc, _axisLocal);
            if (_fTargetAxis != null) _fTargetAxis.SetValue(cpc, _axisLocal);
            if (_fTargetRotation != null)
                _fTargetRotation.SetValue(cpc, new Vector2(0f, _yawDeg));
        }

        // --------- compensacao do NoFriendlyFire do mod-solo-magias ---------
        static bool SoloFriendlyFireActive()
        {
            if (_clock < _nextSoloFFCheck && _cached) return _soloFFActive;
            _nextSoloFFCheck = _clock + 10f;
            bool active = false;
            try
            {
                var t = FindType("MeowgicSoloMagiasPlugin");
                if (t != null)
                {
                    var f = AccessTools.Field(t, "CfgNoFriendlyFire");
                    var entry = f != null ? f.GetValue(null) as ConfigEntry<bool> : null;
                    active = entry != null && entry.Value;
                }
            }
            catch { }
            if (active != _soloFFActive)
                MeowgicNemesisPlugin.Log.LogInfo("[Nemesis] NoFriendlyFire do mod solo: " + active +
                    " (compensacao de dano " + (active ? "LIGADA" : "desligada") + ").");
            _soloFFActive = active;
            return active;
        }

        public static void OnHitFireball(object instance, object fb)
        {
            if (!MeowgicNemesisPlugin.Enabled.Value || instance == null || fb == null) return;
            if (!SoloFriendlyFireActive()) return; // vanilla cuida (tick de queimadura)
            if (_mDamage == null) return;
            var fbComp = fb as Component;
            if (fbComp == null) return;
            // chave do projeto (dono+instance): o solo usa a mesma uniao
            // "owner:N" (instance IDs divergem entre mods); aqui o owner ja
            // foi lido abaixo, entao o dedupe vem depois dele.
            int fbId = fbComp.GetInstanceID();

            int owner = -1;
            try
            {
                var m = AccessTools.Method(fb.GetType(), "GetOwner");
                if (m != null) owner = (int)m.Invoke(fb, null);
            }
            catch { }
            int dmg = FireballInt(fb, "damage", 0);
            if (dmg <= 0 || owner < 0) return;

            bool ontoPlayer = _localPlayer != null && ReferenceEquals(instance, _localPlayer) && owner == _nemNetId;
            bool ontoNemesis = IsNemesis(instance) && _nemNetId >= 0 && owner != _nemNetId;
            if (!ontoPlayer && !ontoNemesis) return;
            if (ontoNemesis && _mFindPlayer != null)
            {
                // magia de monstro/ambiente nao entra aqui (owner nao e jogador): so compensa magia de jogador em jogador
                object ownerPlayer = null;
                try { ownerPlayer = _mFindPlayer.Invoke(null, new object[] { owner }); } catch { }
                if (ownerPlayer == null) return;
            }
            string key = "owner:" + owner + ":" + fbId;
            if (_compensated.Contains(hashOf(key))) return;
            _compensated.Add(hashOf(key));
            if (_compensated.Count > 400) _compensated.Clear();
            try { _mDamage.Invoke(instance, new object[] { dmg, Pos(fbComp) }); }
            catch (Exception ex) { MeowgicNemesisPlugin.Log.LogWarning("[Nemesis] dano compensatorio falhou: " + ex.Message); }
        }

        static int hashOf(string s)
        {
            unchecked
            {
                int h = 23;
                foreach (char c in s) h = h * 31 + c;
                return h;
            }
        }
    }
}
