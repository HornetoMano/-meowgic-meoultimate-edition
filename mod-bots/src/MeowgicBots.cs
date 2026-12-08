// MeowgicBots - bots companheiros + menu de configuracao + painel lateral de magias.
//
// Como funciona (engenharia reversa de Assembly-CSharp.dll / ObjectNet):
//   * O jogador local e um ControllerPlayerCharacter", spawnado pelo
//     NetworkManager a partir de playerPrefabToSpawn. Este mod clona esse
//     spawn via NetworkGameObject.NetworkInstantiate(prefab, pos, rot) -
//     o bot entra como um jogador normal (ObjectNet replica em co-op).
//   * Movimento do bot: patch em ControllerPlayerCharacter.UpdateAxis()
//     (mesmo ponto do mod de joystick). Para bots, sobrescreve
//     MovementAxis/ActiveMovementAxis/TargetMovementAxis com o vetor local
//     desejado e zera o mouse via patch em GetAxis("Mouse X/Y").
//   * Visibilidade: bot Active fica com skin na layer 15 (some da camera, tb.
//     na 3a pessoa do jogador); ForceBotVisible impoe o visual de jogador
//     remoto (PassiveStart: skin layer 0, maos off) todo frame.
//   * IA simples (tick em ActiveUpdate, que roda todo frame no host):
//     seguir o lider em orbita, encarar/inimigo mais proximo, pular
//     obstaculo a frente, conjurar via FireFireball(owner,id,pos,dir)
//     direto (dispensa varinha/voz), regen de vida configuravel.
//   * Painel lateral: cruza fireballs[] (magias do personagem) com
//     usedSpells (magias ja conjuradas/coletadas, gravadas pelo jogo em
//     HandleMagicWand) e mostra o progresso + o que o reconhecedor esta ouvindo.
//   * Menu de configuracao (IMGUI, tecla Insert): contagem de bots,
//     distancia de seguir, velocidade, intervalo/chance de cast, regen,
//     botoes de adicionar/remover bot. Tudo persiste no .cfg do BepInEx.

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MeowgicBots
{
    [BepInPlugin(PluginGuid, "Meowgic - Bots Companheiros + Painel de Magias", PluginVersion)]
    public class MeowgicBotsPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.bots";
        public const string PluginVersion = "1.7.0";

        internal static ManualLogSource Log;
        internal static MeowgicBotsPlugin PluginInstance;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> AutoMaintain;
        internal static ConfigEntry<int> TargetBotCount;
        internal static ConfigEntry<bool> ShowSpellsPanel;
        internal static ConfigEntry<KeyboardShortcut> KeyPanel;
        internal static ConfigEntry<KeyboardShortcut> KeyMenu;
        internal static ConfigEntry<bool> FollowEnabled;
        internal static ConfigEntry<float> FollowDistance;
        internal static ConfigEntry<float> WanderRadius;
        internal static ConfigEntry<float> SpeedFactor;
        internal static ConfigEntry<bool> CastingEnabled;
        internal static ConfigEntry<float> CastInterval;
        internal static ConfigEntry<float> CastRange;
        internal static ConfigEntry<float> CastChance;
        internal static ConfigEntry<float> BotRegenPercent;
        internal static ConfigEntry<bool> RandomizeAppearance;
        internal static ConfigEntry<bool> ForceBotVisible;
        internal static ConfigEntry<bool> HumanLike;
        internal static ConfigEntry<float> AimErrorDegrees;
        internal static ConfigEntry<float> TurnSpeedDegPerSec;
        internal static ConfigEntry<float> AimSettleSeconds;
        internal static ConfigEntry<bool> PreciseParkour;

        void Awake()
        {
            PluginInstance = this;
            Log = Logger;
            Enabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o mod inteiro.");
            AutoMaintain = Config.Bind("Bots", "AutoMaintainBotCount", false,
                "true = mantem sempre TargetBotCount bots vivos (respawn ao trocar de cena).");
            TargetBotCount = Config.Bind("Bots", "TargetBotCount", 1, "Numero alvo de bots (0-3).");
            ShowSpellsPanel = Config.Bind("Interface", "ShowSpellsPanel", true,
                "Mostra o painel lateral de magias coletadas.");
            KeyPanel = Config.Bind("Interface", "ToggleSpellsPanelKey", new KeyboardShortcut(KeyCode.KeypadPlus),
                "Tecla que liga/desliga o painel de magias.");
            KeyMenu = Config.Bind("Interface", "ToggleConfigMenuKey", new KeyboardShortcut(KeyCode.Insert),
                "Tecla que abre/fecha o menu de configuracao dos bots.");
            FollowEnabled = Config.Bind("Comportamento", "FollowLeader", true, "Bots seguem o jogador local em orbita.");
            FollowDistance = Config.Bind("Comportamento", "FollowDistance", 2.5f, "Distancia (m) de orbita em volta do lider.");
            WanderRadius = Config.Bind("Comportamento", "WanderRadius", 6f, "Raio (m) de passeio quando nao esta seguindo de perto.");
            SpeedFactor = Config.Bind("Comportamento", "SpeedFactor", 1f, "Multiplica o vetor de movimento dos bots (0.3-1.5).");
            CastingEnabled = Config.Bind("Comportamento", "CastingEnabled", true, "Bots conjuram magias (FireFireball direto).");
            CastInterval = Config.Bind("Comportamento", "CastIntervalSeconds", 6f, "Segundos entre conjuracoes tentadas por bot.");
            CastRange = Config.Bind("Comportamento", "CastRange", 25f, "Alcance (m) para mirar num inimigo.");
            CastChance = Config.Bind("Comportamento", "CastChancePercent", 70f, "Chance (%) de conjurar quando o intervalo vence.");
            BotRegenPercent = Config.Bind("Comportamento", "BotRegenPercentPerSecond", 0.2f,
                "Regen dos bots (% da vida maxima/segundo; 0.2% = 0,2 HP/s com max 100).");
            RandomizeAppearance = Config.Bind("Aparencia", "RandomizeBotAppearance", true,
                "true = cada bot nasce com aparencia aleatoria (pelagem/estrelas/olhos/pele/chapeu/varinha).");
            ForceBotVisible = Config.Bind("Aparencia", "ForceBotsVisible", true,
                "true = bots visiveis na 1a/3a pessoa: forca a skin na layer 0 como jogador remoto (PassiveStart). Sem isso o jogo deixa o bot Active na layer 15 e ele some da camera.");
            HumanLike = Config.Bind("Comportamento", "HumanLikeAI", true,
                "true = IA humanizada: mira com erro/reacao e velocidade de virada limitada, alvo grudento por alguns segundos, strafe em combate, separacao entre bots, pulo com tempo de reacao, nao anda para fora de plataforma, passeio quando o lider esta parado.");
            AimErrorDegrees = Config.Bind("Comportamento", "AimErrorDegrees", 5f,
                "Erro aleatorio de mira por cast (+/- graus de yaw; pitch = metade). 0 = mira perfeita.");
            TurnSpeedDegPerSec = Config.Bind("Comportamento", "TurnSpeedDegPerSec", 170f,
                "Velocidade maxima de virada do bot (graus/s) com a IA humanizada.");
            AimSettleSeconds = Config.Bind("Comportamento", "AimSettleSeconds", 0.35f,
                "Tempo encarando o inimigo (dentro de ~20 graus) antes de conjurar nele. 0 = conjura assim que vira.");
            PreciseParkour = Config.Bind("Comportamento", "PreciseParkourMode", true,
                "Modo parkour preciso: bots pulam escadas, degraus e buracos de quebra-cabeca SEM errar (sem atraso/skip humano do pulo, virada rapida no trajeto, reta no ar ate pousar). Se cair no vazio, e resgatado para perto de voce. false = pulos humanizados atuais (com falhas de proposito).");

            var harmony = new Harmony(PluginGuid);
            try
            {
                BotsPatches.PatchAll(harmony);
                Log.LogInfo("[Bots] patches aplicados (ActiveUpdate, UpdateAxis, GetAxis). Visibilidade 3a pessoa: skin dos bots forcada na layer 0.");
            }
            catch (Exception ex)
            {
                Log.LogError("[Bots] falha ao aplicar patches: " + ex);
            }
            Log.LogInfo("[Bots] carregado. Insert=menu de configuracao, KP+ = painel de magias. Bots via menu (precisa estar numa partida como host/solo).");
        }
    }

    // --------------------------------------------------------------- patches
    internal static class BotsPatches
    {
        public static void PatchAll(Harmony harmony)
        {
            var cpc = BotsRuntime.FindType("ControllerPlayerCharacter");
            BotsRuntime.CpcType = cpc;
            if (cpc == null) throw new Exception("ControllerPlayerCharacter nao encontrado");
            var active = AccessTools.Method(cpc, "ActiveUpdate");
            if (active != null) harmony.Patch(active, postfix: new HarmonyMethod(typeof(BotsPatches), nameof(ActiveUpdatePostfix)));
            var updAxis = AccessTools.Method(cpc, "UpdateAxis");
            if (updAxis != null) harmony.Patch(updAxis, postfix: new HarmonyMethod(typeof(BotsPatches), nameof(UpdateAxisPostfix)));
            var getAxis = AccessTools.Method(cpc, "GetAxis");
            if (getAxis != null) harmony.Patch(getAxis, postfix: new HarmonyMethod(typeof(BotsPatches), nameof(GetAxisPostfix)));
            var admg = AccessTools.Method(cpc, "ADamage");
            if (admg != null) harmony.Patch(admg, prefix: new HarmonyMethod(typeof(BotsPatches), nameof(BotADamagePrefix)));
            // ActiveStart do bot chama Inventory.Clear() (singleton global!
            // apagava o inventario do JOGADOR) e Menu.GameUI(true): neutraliza
            // so durante a janela de spawn do bot.
            var invType = BotsRuntime.FindType("Inventory");
            if (invType != null)
            {
                var clearM = AccessTools.Method(invType, "Clear");
                if (clearM != null) harmony.Patch(clearM, prefix: new HarmonyMethod(typeof(BotsPatches), nameof(InventoryClearPrefix)));
            }
            var menuType = BotsRuntime.FindType("Menu");
            if (menuType != null)
            {
                var gameUi = AccessTools.Method(menuType, "GameUI");
                if (gameUi != null) harmony.Patch(gameUi, prefix: new HarmonyMethod(typeof(BotsPatches), nameof(MenuGameUiPrefix)));
            }
        }

        public static bool InventoryClearPrefix()
        {
            try { return !BotsRuntime.SpawningBot; } catch { return true; }
        }

        public static bool MenuGameUiPrefix(bool b)
        {
            // Na janela do clone: IGNORA qualquer GameUI (true ou false).
            try { return !BotsRuntime.SpawningBot; } catch { return true; }
        }

        // Bot nunca morre de queda: bloqueia ADamage de queda so para bots.
        public static bool BotADamagePrefix(object __instance, int damage)
        {
            try
            {
                if (damage <= 0) return true;
                if (__instance == null || !BotsRuntime.IsBot(__instance)) return true;
                return false;
            }
            catch { return true; }
        }

        public static void ActiveUpdatePostfix()
        {
            if (!MeowgicBotsPlugin.Enabled.Value) return;
            BotsRuntime.Tick();
        }

        public static void UpdateAxisPostfix(object __instance)
        {
            try { BotsRuntime.ApplyBotMovement(__instance); } catch { }
        }

        public static void GetAxisPostfix(object __instance, string axis, ref float __result)
        {
            if ((axis == "Mouse X" || axis == "Mouse Y") && BotsRuntime.IsBot(__instance)) __result = 0f;
        }
    }

    // --------------------------------------------------------------- runtime
    internal class Bot
    {
        public Component Cpc;
        public GameObject Go;
        public string Name;
        public Vector2 AxisLocal;
        public float YawDeg;
        public float OrbitAngle;
        public Vector3 WanderTarget;
        public float NextThink, NextCast, RegenAccum, NextJump, NextVisibilitySweep;
        public bool HasWander;
        // IA humanizada
        public object TargetEnemy;
        public float NextRetarget, AimSince, NextStrafeFlip, StrafeDir = 1f, NextJumpAt, LeaderStillTime, NextWanderPick;
        public Vector3 LeaderPrevPos, TargetPrevPos, TargetVel;
        public bool HasLeaderPrev, HasTargetPrev;
        public object PrevTarget;
        // parkour preciso
        public bool JumpCommit, HasPrevY;
        public float PrevY, NextRescueLog;
    }

    internal static class BotsRuntime
    {
        public static Type CpcType;
        static Type _charBase, _networkManager, _networkGameObject, _supporterPackType, _activateHatType;
        static MethodInfo _mActivePlayer, _mAllPlayers, _mAllEnemies, _mInstance, _mIsRunningLogic;
        static MethodInfo _mNetInstantiate, _mNetDestroy, _mFireFireball, _mAddHealth, _mHealth, _mAddStamina, _mGetNetworkId;
        static MethodInfo _mGetCurrentSpell, _mIsGrounded, _mReviveBot;
        static FieldInfo _fPlayerPrefab, _fFireballs, _fUsedSpells, _fLastSpell, _fStamina, _fDefaultHealth;
        static FieldInfo _fMovement, _fActiveAxis, _fTargetAxis, _fTargetRotation, _fHatName, _fPlayerName;
        static FieldInfo _fColor, _fColorStars, _fColorBody, _fColorEye, _fColorSkin, _fColorHat, _fHatVar, _fWandVar, _fSkinSet, _fHatsArr;
        static FieldInfo _fHandsSetGo; // GameObjectSet "hands" (o "skin" ja esta em _fSkinSet)
        static MethodInfo _mSetLayer, _mSetActive; // GameObjectSet.Layer(int) / .Active(bool)
        static bool _cached;

        public static readonly List<Bot> Bots = new List<Bot>();
        static readonly HashSet<int> _botIds = new HashSet<int>();
        static object _localPlayer;
        static int _lastTickFrame = -1;
        static bool _pendingSpawn;
        static float _nextScan, _nextPanelRefresh;
        static float _botSpawnAt = -100f;
        static bool _uiRestoredAfterSpawn = true;
        static string _sceneName = "";
        static readonly string[] BotNames = { "Bot Bolota", "Bot Mimi", "Bot Luna" };

        // snapshot do painel lateral
        public static readonly List<string> PanelLines = new List<string>();
        public static string PanelProgress = "";
        public static string PanelListening = "";
        public static bool ConfigDirty;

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
            if (_activateHatType != null) _fHatName = AccessTools.Field(_activateHatType, "hat");
            if (CpcType != null)
            {
                _fFireballs = AccessTools.Field(CpcType, "fireballs");
                _fUsedSpells = AccessTools.Field(CpcType, "usedSpells");
                _fLastSpell = AccessTools.Field(CpcType, "LastSpell");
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
                _fHatsArr = AccessTools.Field(CpcType, "hats");
                _mFireFireball = AccessTools.Method(CpcType, "FireFireball");
                _mIsGrounded = AccessTools.Method(CpcType, "IsGrounded");
                _mReviveBot = AccessTools.Method(CpcType, "Revive");
                _mAddHealth = AccessTools.Method(CpcType, "AddHealth");
                _mHealth = AccessTools.Method(CpcType, "Health");
                _mAddStamina = AccessTools.Method(CpcType, "AddStamina");
                _mGetNetworkId = CpcType.GetMethod("GetNetworkId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            if (_charBase != null)
            {
                _mActivePlayer = AccessTools.Method(_charBase, "ActivePlayer");
                _mAllPlayers = AccessTools.Method(_charBase, "AllPlayers");
                _mAllEnemies = AccessTools.Method(_charBase, "AllEnemies");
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
            var sr = FindType("SpellRecognizer");
            if (sr != null) _mGetCurrentSpell = AccessTools.Method(sr, "GetCurrentSpell");
            var gos = FindType("GameObjectSet");
            if (gos != null)
            {
                _mSetLayer = AccessTools.Method(gos, "Layer");
                _mSetActive = AccessTools.Method(gos, "Active");
            }
            MeowgicBotsPlugin.Log.LogInfo("[Bots] tipos: NM=" + (_networkManager != null) + " prefab=" + (_fPlayerPrefab != null) +
                " NetInst=" + (_mNetInstantiate != null) + " FireFireball=" + (_mFireFireball != null));
        }

        public static bool IsBot(object cpc)
        {
            if (cpc == null) return false;
            var comp = cpc as Component;
            return comp != null && _botIds.Contains(comp.GetInstanceID());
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
                var r = _mAllEnemies != null ? _mAllEnemies.Invoke(null, null) : null;
                return r as object[] ?? (r == null ? new object[0] : new[] { r });
            }
            catch { return new object[0]; }
        }

        static Vector3 Pos(object comp)
        {
            return comp != null ? ((Component)comp).transform.position : Vector3.zero;
        }

        public static void Tick()
        {
            if (Time.frameCount == _lastTickFrame) return;
            _lastTickFrame = Time.frameCount;
            try { TickInner(); }
            catch (Exception ex) { MeowgicBotsPlugin.Log.LogWarning("[Bots] tick erro: " + ex.Message); }
        }

        static void TickInner()
        {
            Cache();
            // teclas de UI
            if (MeowgicBotsPlugin.KeyMenu.Value.IsDown()) BotHudBehaviour.ToggleMenu = !BotHudBehaviour.ToggleMenu;
            if (MeowgicBotsPlugin.KeyPanel.Value.IsDown())
                MeowgicBotsPlugin.ShowSpellsPanel.Value = !MeowgicBotsPlugin.ShowSpellsPanel.Value;

            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != _sceneName)
            {
                _sceneName = scene;
                Bots.Clear(); _botIds.Clear(); _pendingSpawn = false;
                MeowgicBotsPlugin.Log.LogInfo("[Bots] cena mudou para '" + scene + "': lista de bots reiniciada.");
            }

            // Restaura a UI do jogador (orb de mana/itens) apos o spawn do bot.
            if (_botSpawnAt > 0f && Time.time - _botSpawnAt > 1f && Time.time - _botSpawnAt < 3f && !_uiRestoredAfterSpawn)
            {
                _uiRestoredAfterSpawn = true;
                try
                {
                    var menuType = FindType("Menu");
                    var m = menuType != null ? AccessTools.Method(menuType, "GameUI") : null;
                    m?.Invoke(null, new object[] { true });
                }
                catch { }
            }
            object p = ActivePlayer();
            bool playerChanged = !ReferenceEquals(p, _localPlayer);
            _localPlayer = p;
            if (p != null && playerChanged)
            {
                MeowgicBotsPlugin.Log.LogInfo("[Bots] jogador local detectado na cena '" + scene + "'.");
                AttachHud(p);
            }
            if (_localPlayer == null) return;

            // registra bot recem-spawnado
            if (_pendingSpawn)
            {
                _pendingSpawn = false;
                foreach (var cand in AllPlayers())
                {
                    if (cand == null || ReferenceEquals(cand, _localPlayer)) continue;
                    var comp = (Component)cand;
                    if (_botIds.Contains(comp.GetInstanceID())) continue;
                    RegisterBot(comp);
                    break;
                }
            }

            CleanupBots();

            if (MeowgicBotsPlugin.AutoMaintain.Value)
            {
                int want = Mathf.Clamp(MeowgicBotsPlugin.TargetBotCount.Value, 0, 3);
                if (Bots.Count < want) SpawnBot();
                else if (Bots.Count > want) RemoveBot(Bots[Bots.Count - 1]);
            }

            foreach (var b in Bots) ThinkAndCast(b);

            if (Time.time >= _nextPanelRefresh)
            {
                _nextPanelRefresh = Time.time + 0.5f;
                RefreshPanel();
            }
            if (ConfigDirty)
            {
                ConfigDirty = false;
                try { MeowgicBotsPlugin.PluginInstance.Config.Save(); } catch { }
            }
        }

        static void AttachHud(object player)
        {
            try
            {
                var comp = (Component)player;
                if (comp.GetComponent<BotHudBehaviour>() == null)
                    comp.gameObject.AddComponent<BotHudBehaviour>();
            }
            catch (Exception ex) { MeowgicBotsPlugin.Log.LogWarning("[Bots] falha ao anexar HUD: " + ex.Message); }
        }

        static void CleanupBots()
        {
            for (int i = Bots.Count - 1; i >= 0; i--)
            {
                var b = Bots[i];
                if (b.Cpc == null)
                {
                    if (b.Go != null) _botIds.Remove(b.Go.GetInstanceID());
                    if (b.Cpc != null) _botIds.Remove(b.Cpc.GetInstanceID());
                    Bots.RemoveAt(i);
                }
            }
        }

        public static bool SpawnBot()
        {
            Cache();
            if (_localPlayer == null) { MeowgicBotsPlugin.Log.LogWarning("[Bots] sem jogador local (entre numa partida)."); return false; }
            object nm = null;
            try { nm = _mInstance != null ? _mInstance.Invoke(null, null) : null; } catch { }
            bool host = false;
            try { host = nm != null && _mIsRunningLogic != null && (bool)_mIsRunningLogic.Invoke(nm, null); } catch { }
            if (nm == null || !host)
            {
                MeowgicBotsPlugin.Log.LogWarning("[Bots] NetworkManager nao esta como host/servidor - entre numa partida solo/coop primeiro.");
                return false;
            }
            GameObject prefab = null;
            try { prefab = _fPlayerPrefab != null ? _fPlayerPrefab.GetValue(nm) as GameObject : null; } catch { }
            if (prefab == null) prefab = ((Component)_localPlayer).gameObject;
            Vector3 lp = Pos(_localPlayer);
            float ang = Bots.Count * 2.1f + 0.7f;
            Vector3 pos = lp + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * 2f + Vector3.up * 0.5f;
            bool ok = false;
            SpawningBot = true; // janela do ActiveStart do bot (Inventory/GameUI)
            try { ok = _mNetInstantiate != null && (bool)_mNetInstantiate.Invoke(null, new object[] { prefab, pos, Quaternion.identity }); }
            catch (Exception ex) { MeowgicBotsPlugin.Log.LogError("[Bots] NetworkInstantiate falhou: " + ex.Message); }
            finally { SpawningBot = false; _botSpawnAt = Time.time; _uiRestoredAfterSpawn = false; }
            if (!ok)
            {
                MeowgicBotsPlugin.Log.LogError("[Bots] nao consegui spawnar o bot (NetworkInstantiate retornou false).");
                return false;
            }
            _pendingSpawn = true;
            MeowgicBotsPlugin.Log.LogInfo("[Bots] spawn solicitado; aguardando registro do bot...");
            return true;
        }

        // Visibilidade: o jogo trata jogador remoto (PassiveStart) com skin na
        // layer 0 e jogador local/"Active" (ActiveStart/Respawn/EnableRagdoll)
        // com skin na layer 15 (escondida da propria camera; so volta a 0 quando
        // ELE entra em 3a pessoa). Bot spawnado via NetworkInstantiate pelo host
        // e Active, logo nascia invisivel e nao aparecia na 3a pessoa do jogador.
        // Aqui forcamos o visual de jogador remoto: skin.Layer(0) + maos off,
        // repetido todo frame (Respawn/EnableRagdoll/toggle de visao do bot
        // recolocam a 15). Com sweep=true, renderers presos na 15 fora da lista
        // da skin (chapeu, nome, corpo) tambem voltam para a 0 - menos os das maos.
        static int SampleSkinLayer(Component cpc)
        {
            try
            {
                object skin = _fSkinSet != null ? _fSkinSet.GetValue(cpc) : null;
                if (skin == null) return -1;
                var lst = skin.GetType().GetField("list", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(skin) as GameObject[];
                if (lst != null && lst.Length > 0 && lst[0] != null) return lst[0].layer;
            }
            catch { }
            return -1;
        }

        static int ForceBotVisible(Component cpc, bool sweepRenderers)
        {
            int fixed15 = 0;
            try
            {
                if (cpc == null || !MeowgicBotsPlugin.ForceBotVisible.Value) return 0;
                object skin = _fSkinSet != null ? _fSkinSet.GetValue(cpc) : null;
                if (skin != null && _mSetLayer != null) _mSetLayer.Invoke(skin, new object[] { 0 });
                object hands = _fHandsSetGo != null ? _fHandsSetGo.GetValue(cpc) : null;
                if (hands != null && _mSetActive != null) _mSetActive.Invoke(hands, new object[] { false });
                if (!sweepRenderers) return 0;

                var handIds = new HashSet<int>();
                if (hands != null)
                {
                    var lst = hands.GetType().GetField("list", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(hands) as GameObject[];
                    if (lst != null) foreach (var g in lst) if (g != null) handIds.Add(g.GetInstanceID());
                }
                foreach (var r in cpc.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r.gameObject.layer != 15) continue;
                    bool inHands = false;
                    for (Transform t = r.transform; t != null; t = t.parent)
                        if (handIds.Contains(t.gameObject.GetInstanceID())) { inHands = true; break; }
                    if (inHands) continue;
                    r.gameObject.layer = 0;
                    fixed15++;
                }
            }
            catch { }
            return fixed15;
        }

        static void RegisterBot(Component cpc)
        {
            string name = BotNames[Bots.Count % BotNames.Length];
            var b = new Bot
            {
                Cpc = cpc,
                Go = cpc.gameObject,
                Name = name,
                OrbitAngle = Bots.Count * 2.1f,
                YawDeg = 0f,
                NextCast = Time.time + 2f,
            };
            Bots.Add(b);
            _botIds.Add(cpc.gameObject.GetInstanceID());
            _botIds.Add(cpc.GetInstanceID());
            // camera/listeners do bot nao podem disputar com a do jogador
            foreach (var cam in cpc.GetComponentsInChildren<Camera>(true)) cam.enabled = false;
            foreach (var lis in cpc.GetComponentsInChildren<AudioListener>(true)) lis.enabled = false;
            // bot Active nasce com skin na layer 15 (invisivel p/ camera): forcar
            // o visual de jogador remoto (layer 0) p/ aparecer na 1a/3a pessoa.
            int skinLayerBefore = SampleSkinLayer(cpc);
            int fixed15 = ForceBotVisible(cpc, true);
            b.NextVisibilitySweep = Time.time + 2f;
            MeowgicBotsPlugin.Log.LogInfo("[Bots] visibilidade de " + name + ": skin layer " + skinLayerBefore +
                " -> 0 (renderers corrigidos da layer 15: " + fixed15 + "), maos desligadas como jogador remoto.");
            // nome visivel
            try
            {
                if (_fPlayerName != null)
                {
                    var tn = _fPlayerName.GetValue(cpc);
                    var prop = tn != null ? tn.GetType().GetProperty("text") : null;
                    prop?.SetValue(tn, name, null);
                }
            }
            catch { }
            if (MeowgicBotsPlugin.RandomizeAppearance.Value) RandomizeAppearance(cpc, name);
            MeowgicBotsPlugin.Log.LogInfo("[Bots] bot registrado: " + name + " (id objeto " + cpc.gameObject.GetInstanceID() + ").");
        }

        static void SetNetVar(FieldInfo f, object inst, object value)
        {
            try
            {
                if (f == null) return;
                object nv = f.GetValue(inst);
                if (nv == null) return;
                var m = nv.GetType().GetMethod("SetValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                m?.Invoke(nv, new object[] { value });
            }
            catch { }
        }

        static int ArrayLen(object owner, object arr)
        {
            try { return arr is Array a ? a.Length : 0; } catch { return 0; }
        }

        static void RandomizeAppearance(Component cpc, string botName)
        {
            try
            {
                float hue = UnityEngine.Random.value;
                Color body = Color.HSVToRGB(hue, UnityEngine.Random.Range(0.35f, 0.75f), UnityEngine.Random.Range(0.75f, 1f));
                Color stars = Color.HSVToRGB(Mathf.Repeat(hue + 0.08f, 1f), 0.3f, 1f);
                Color body2 = Color.HSVToRGB(Mathf.Repeat(hue + 0.04f, 1f), 0.5f, UnityEngine.Random.Range(0.4f, 0.6f));
                Color eye = Color.HSVToRGB(UnityEngine.Random.value, 0.6f, 0.9f);
                SetNetVar(_fColor, cpc, body);
                SetNetVar(_fColorStars, cpc, stars);
                SetNetVar(_fColorBody, cpc, body2);
                SetNetVar(_fColorEye, cpc, eye);

                int skinIdx = 0, hatIdx = 0;
                try
                {
                    object skinSet = _fSkinSet != null ? _fSkinSet.GetValue(cpc) : null;
                    object refs = skinSet != null ? skinSet.GetType().GetField("refPoints", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(skinSet) : null;
                    int skinLen = ArrayLen(skinSet, refs);
                    if (skinLen > 0) skinIdx = UnityEngine.Random.Range(0, skinLen);
                }
                catch { }
                try
                {
                    var hats = _fHatsArr != null ? _fHatsArr.GetValue(cpc) as Array : null;
                    if (hats != null && hats.Length > 0) hatIdx = UnityEngine.Random.Range(0, hats.Length);
                }
                catch { }
                SetNetVar(_fColorSkin, cpc, skinIdx);
                SetNetVar(_fHatVar, cpc, hatIdx);
                SetNetVar(_fColorHat, cpc, UnityEngine.Random.Range(0, 4));
                SetNetVar(_fWandVar, cpc, UnityEngine.Random.Range(0, 8));
                MeowgicBotsPlugin.Log.LogInfo("[Bots] aparencia aleatoria de " + botName + ": cor #" +
                    ColorUtility.ToHtmlStringRGB(body) + " pele=" + skinIdx + " chapeuIdx=" + hatIdx + ".");
            }
            catch (Exception ex)
            {
                MeowgicBotsPlugin.Log.LogWarning("[Bots] aparencia aleatoria falhou: " + ex.Message);
            }
        }

        public static void RemoveBot(Bot b)
        {
            if (b == null) return;
            try { _mNetDestroy?.Invoke(null, new object[] { b.Go }); }
            catch { try { UnityEngine.Object.Destroy(b.Go); } catch { } }
            Bots.Remove(b);
            if (b.Go != null) _botIds.Remove(b.Go.GetInstanceID());
            if (b.Cpc != null) _botIds.Remove(b.Cpc.GetInstanceID());
            MeowgicBotsPlugin.Log.LogInfo("[Bots] bot removido: " + b.Name);
        }

        public static void RemoveLastBot()
        {
            if (Bots.Count > 0) RemoveBot(Bots[Bots.Count - 1]);
        }

        static void ThinkAndCast(Bot b)
        {
            if (b.Cpc == null) return;
            // mantem o bot visivel: Respawn/EnableRagdoll/toggle (KeyView) recolocam
            // a skin Active na layer 15 e ligam as maos; corrigimos todo frame
            // (varredura completa de renderers so de 2 em 2 s).
            bool sweep = Time.time >= b.NextVisibilitySweep;
            if (sweep) b.NextVisibilitySweep = Time.time + 2f;
            ForceBotVisible(b.Cpc, sweep);
            Vector3 myPos = Pos(b.Cpc);
            Vector3 leaderPos = Pos(_localPlayer);
            bool human = MeowgicBotsPlugin.HumanLike.Value;
            bool precise = MeowgicBotsPlugin.PreciseParkour.Value;
            float dt = Time.deltaTime;

            // lider parado? (p/ passeio em vez de orbita perfeita)
            if (b.HasLeaderPrev && dt > 0f)
            {
                float leaderSpeed = Vector3.Distance(leaderPos, b.LeaderPrevPos) / dt;
                b.LeaderStillTime = leaderSpeed < 0.3f ? b.LeaderStillTime + dt : 0f;
            }
            b.LeaderPrevPos = leaderPos; b.HasLeaderPrev = true;

            AntiFallRescueCheck(b, myPos, leaderPos, dt); // sempre: queda nunca mata bot

            // alvo: grudento por alguns segundos (humano nao troca de alvo todo frame)
            object enemy = PickTarget(b, myPos, human);
            bool inCombat = enemy != null && Vector3.Distance(myPos, Pos(enemy)) <= MeowgicBotsPlugin.CastRange.Value;

            if (inCombat)
            {
                Vector3 ePos = Pos(enemy);
                Vector3 toE = ePos - myPos; toE.y = 0;
                float distE = toE.magnitude;
                if (toE.sqrMagnitude > 0.01f)
                {
                    float wantYaw = Mathf.Atan2(toE.x, toE.z) * Mathf.Rad2Deg;
                    b.YawDeg = TurnToward(b.YawDeg, wantYaw, human && !precise);
                    float diff = Mathf.Abs(Mathf.DeltaAngle(b.YawDeg, wantYaw));
                    if (diff < 20f) { if (b.AimSince <= 0f) b.AimSince = Time.time; }
                    else b.AimSince = 0f;
                }
                UpdateTargetVelocity(b, enemy, ePos, dt);
                if (human) CombatStrafe(b, myPos, ePos, toE, distE);
                else b.AxisLocal = Vector2.zero;
                if (Time.time >= b.NextCast)
                {
                    b.NextCast = Time.time + MeowgicBotsPlugin.CastInterval.Value * (0.8f + UnityEngine.Random.value * 0.4f);
                    if (UnityEngine.Random.value * 100f < MeowgicBotsPlugin.CastChance.Value)
                    {
                        bool settled = !human || (b.AimSince > 0f && Time.time - b.AimSince >= MeowgicBotsPlugin.AimSettleSeconds.Value);
                        if (!settled || !HasLineOfSight(b, enemy)) { /* ainda virando / sem visada: segura o cast */ }
                        else CastAt(b, enemy);
                    }
                }
            }
            else if (MeowgicBotsPlugin.FollowEnabled.Value)
            {
                b.AimSince = 0f;
                if (human && b.LeaderStillTime > 6f && Time.time >= b.NextWanderPick || (human && b.LeaderStillTime > 6f && !b.HasWander))
                {
                    b.NextWanderPick = Time.time + UnityEngine.Random.Range(4f, 8f);
                    b.WanderTarget = leaderPos + UnityEngine.Random.insideUnitSphere * MeowgicBotsPlugin.FollowDistance.Value * 1.6f;
                    b.WanderTarget.y = leaderPos.y;
                    b.HasWander = true;
                }
                if (human && b.LeaderStillTime > 6f && b.HasWander && Vector3.Distance(myPos, b.WanderTarget) > 1f)
                {
                    MoveToward(b, b.WanderTarget, myPos);
                }
                else
                {
                    b.OrbitAngle += dt * 0.15f;
                    float radius = MeowgicBotsPlugin.FollowDistance.Value;
                    if (human) radius *= 1f + 0.25f * Mathf.Sin(Time.time * 0.35f + b.OrbitAngle * 3f);
                    Vector3 anchor = leaderPos + new Vector3(Mathf.Cos(b.OrbitAngle), 0, Mathf.Sin(b.OrbitAngle)) * radius;
                    if (human) anchor = SeparateFromOthers(b, anchor, myPos);
                    MoveToward(b, anchor, myPos);
                }
                if (Time.time >= b.NextCast)
                {
                    b.NextCast = Time.time + MeowgicBotsPlugin.CastInterval.Value * (0.8f + UnityEngine.Random.value * 0.4f);
                    if (UnityEngine.Random.value * 100f < MeowgicBotsPlugin.CastChance.Value)
                        CastAt(b, null);
                }
            }
            else
            {
                b.AimSince = 0f;
                if (!b.HasWander || Vector3.Distance(myPos, b.WanderTarget) < 1f)
                {
                    b.WanderTarget = leaderPos + UnityEngine.Random.insideUnitSphere * MeowgicBotsPlugin.WanderRadius.Value;
                    b.WanderTarget.y = leaderPos.y;
                    b.HasWander = true;
                }
                MoveToward(b, b.WanderTarget, myPos);
            }

            // parkour preciso no ar: segue reto para a frente ate pousar
            // (sem strafe/virada que jogue o bot para fora da plataforma de pouso)
            if (precise && b.JumpCommit)
            {
                if (BotGrounded(b)) b.JumpCommit = false;
                else b.AxisLocal = new Vector2(0f, Mathf.Clamp(MeowgicBotsPlugin.SpeedFactor.Value, 0f, 1f));
            }

            // regen do bot
            try
            {
                int hp = _mHealth != null ? (int)_mHealth.Invoke(b.Cpc, null) : 100;
                int maxHp = 100;
                if (_fDefaultHealth != null) { int d = (int)_fDefaultHealth.GetValue(b.Cpc); if (d > 0) maxHp = d; }
                if (hp > 0 && hp < maxHp)
                {
                    b.RegenAccum += Time.deltaTime * maxHp * MeowgicBotsPlugin.BotRegenPercent.Value / 100f;
                    int add = (int)b.RegenAccum;
                    if (add >= 1) { b.RegenAccum -= add; _mAddHealth?.Invoke(b.Cpc, new object[] { add }); }
                }
                else b.RegenAccum = 0f;
            }
            catch { }
        }

        static float TurnToward(float current, float targetYaw, bool human)
        {
            if (!human) return targetYaw;
            float delta = Mathf.DeltaAngle(current, targetYaw);
            float maxStep = MeowgicBotsPlugin.TurnSpeedDegPerSec.Value * Time.deltaTime;
            return current + Mathf.Clamp(delta, -maxStep, maxStep);
        }

        static bool EnemyAlive(object e)
        {
            return e != null && ((Component)e) != null;
        }

        // O Nemesis e um ControllerPlayerCharacter no AllEnemies(): sem este
        // filtro os bots gastavam casts nele (e, com o anti-friendly-fire do
        // solo desligado, o machucavam como inimigo). Bots nao miram nele.
        static bool IsNemesisObject(object o)
        {
            try
            {
                var comp = o as Component;
                if (comp == null) return false;
                if (_botIds.Contains(comp.GetInstanceID())) return true;
                var tn = comp.gameObject.name ?? "";
                if (tn.IndexOf("Container", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (_fPlayerName != null)
                {
                    object nameObj = null;
                    try { nameObj = _fPlayerName.GetValue(comp); } catch { }
                    if (nameObj != null)
                    {
                        string nm = null;
                        try
                        {
                            var prop = nameObj.GetType().GetProperty("text");
                            if (prop != null) nm = prop.GetValue(nameObj, null) as string;
                        }
                        catch { }
                        if (!string.IsNullOrEmpty(nm) && nm.IndexOf("NEMESIS", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                        // tambem: jogador (nao-bot) tem o componente de nome;
                        // inimigo nao. Sem nome NEMESIS, continua sendo jogador.
                        return true;
                    }
                }
                return false;
            }
            catch { return false; }
        }

        static object PickTarget(Bot b, Vector3 myPos, bool human)
        {
            if (!MeowgicBotsPlugin.CastingEnabled.Value) { b.TargetEnemy = null; return null; }
            object kept = b.TargetEnemy;
            if (kept != null && IsNemesisObject(kept)) { kept = null; b.TargetEnemy = null; b.AimSince = 0f; }
            if (human && EnemyAlive(kept) && Time.time < b.NextRetarget
                && Vector3.Distance(myPos, Pos(kept)) <= MeowgicBotsPlugin.CastRange.Value * 1.3f)
                return kept;
            object best = null; float bestD = float.MaxValue;
            foreach (var e in AllEnemies())
            {
                if (e == null || IsNemesisObject(e)) continue;
                float d = Vector3.Distance(myPos, Pos(e));
                if (d < bestD) { bestD = d; best = e; }
            }
            if (!ReferenceEquals(best, kept)) b.AimSince = 0f;
            b.TargetEnemy = best;
            b.NextRetarget = Time.time + (human ? UnityEngine.Random.Range(2.5f, 5f) : 0.5f);
            return best;
        }

        static void UpdateTargetVelocity(Bot b, object enemy, Vector3 ePos, float dt)
        {
            if (!ReferenceEquals(enemy, b.PrevTarget)) { b.PrevTarget = enemy; b.HasTargetPrev = false; b.TargetVel = Vector3.zero; }
            if (b.HasTargetPrev && dt > 0f)
            {
                Vector3 inst = (ePos - b.TargetPrevPos) / dt; inst.y = 0;
                if (inst.magnitude < 30f) b.TargetVel = Vector3.Lerp(b.TargetVel, inst, 0.3f);
            }
            b.TargetPrevPos = ePos; b.HasTargetPrev = true;
        }

        static bool HasLineOfSight(Bot b, object enemy)
        {
            try
            {
                Vector3 from = Pos(b.Cpc) + Vector3.up * 1.0f;
                Vector3 to = Pos(enemy) + Vector3.up * 0.5f;
                Vector3 d = to - from;
                float dist = d.magnitude;
                if (dist < 0.1f) return true;
                RaycastHit hit;
                if (!Physics.Raycast(from, d.normalized, out hit, dist)) return true;
                Transform enemyT = ((Component)enemy).transform;
                for (Transform t = hit.transform; t != null; t = t.parent)
                    if (t == enemyT) return true;
                return false;
            }
            catch { return true; }
        }

        // combate: mantem distancia de conforto + strafe lateral que troca de lado
        static void CombatStrafe(Bot b, Vector3 myPos, Vector3 ePos, Vector3 toE, float distE)
        {
            if (Time.time >= b.NextStrafeFlip)
            {
                b.StrafeDir = (UnityEngine.Random.value < 0.5f ? -1f : 1f) * UnityEngine.Random.Range(0.4f, 1f);
                b.NextStrafeFlip = Time.time + UnityEngine.Random.Range(1.2f, 3f);
            }
            float preferred = Mathf.Clamp(MeowgicBotsPlugin.CastRange.Value * 0.55f, 5f, 14f);
            float radial = Mathf.Clamp((distE - preferred) * 0.25f, -0.8f, 1f);
            Vector2 axis = new Vector2(b.StrafeDir * 0.6f, radial) * MeowgicBotsPlugin.SpeedFactor.Value;
            if (axis.magnitude > 1f) axis = axis.normalized;
            b.AxisLocal = axis;
            Vector3 fwd = toE.sqrMagnitude > 0.01f ? toE.normalized : Quaternion.Euler(0, b.YawDeg, 0) * Vector3.forward;
            JumpCheck(b, myPos, fwd);
        }

        static Vector3 SeparateFromOthers(Bot b, Vector3 anchor, Vector3 myPos)
        {
            foreach (var o in Bots)
            {
                if (o == b || o.Cpc == null) continue;
                Vector3 op = Pos(o.Cpc);
                float d = Vector3.Distance(myPos, op);
                if (d < 1.4f && d > 0.01f)
                {
                    Vector3 away = myPos - op; away.y = 0;
                    anchor += away.normalized * (1.4f - d);
                }
            }
            Vector3 lp = Pos(_localPlayer);
            float dl = Vector3.Distance(myPos, lp);
            if (dl < 1.2f && dl > 0.01f)
            {
                Vector3 away = myPos - lp; away.y = 0;
                anchor += away.normalized * (1.2f - dl);
            }
            return anchor;
        }

        static bool BotGrounded(Bot b)
        {
            try { return _mIsGrounded != null && (bool)_mIsGrounded.Invoke(b.Cpc, null); }
            catch { return false; }
        }

        static bool HasGroundBelow(Vector3 xz)
        {
            RaycastHit h;
            return Physics.Raycast(xz + Vector3.up * 1.4f, Vector3.down, out h, 3.4f);
        }

        static void DoPreciseJump(Bot b)
        {
            DoJump(b);
            b.JumpCommit = true;
        }

        // Parkour preciso: pula degrau/escada/buraco calculado, sem reacao
        // humana (nada de atraso de 0,12-0,35s nem dos 25% de "esquecer").
        static void PreciseJumpCheck(Bot b, Vector3 myPos, Vector3 fwd)
        {
            if (b.Cpc == null) return;
            if (!BotGrounded(b)) return;             // no ar: nao tenta de novo
            if (Time.time < b.NextJump) return;
            // degrau/parede baixa logo a frente (escadas): ponto de contato
            // acima dos pes -> pula ja, raspando o degrau
            RaycastHit hitStep;
            if (Physics.Raycast(myPos + Vector3.up * 0.35f, fwd, out hitStep, 0.95f)
                && hitStep.point.y > myPos.y + 0.12f)
            {
                DoPreciseJump(b);
                return;
            }
            // buraco a frente: sem chao a 0,75m, com chao ao alem do pulo
            if (!HasGroundBelow(myPos + fwd * 0.75f))
            {
                if (HasGroundBelow(myPos + fwd * 1.6f) || HasGroundBelow(myPos + fwd * 2.2f))
                    DoPreciseJump(b);
            }
        }

        // Anti-queda SEMPRE ativo (nos dois modos): dispara CEDO - muito
        // antes do plano de morte do jogo - e, se a queda ainda assim
        // matar, Revive() no lugar. Queda nunca e instakill para bot.
        // Janela do spawn do bot (ActiveStart dele): Inventory.Clear/GameUI
        // neutralizados nela (ver BotsPatches).
        public static bool SpawningBot;

        static void AntiFallRescueCheck(Bot b, Vector3 myPos, Vector3 leaderPos, float dt)
        {
            if (b.Cpc == null) return;
            // Bot NUNCA morre de queda: resgate imediato ao sair do chao sobre
            // o vazio (bem antes do kill-plane), em qualquer modo.
            bool overVoid = !HasGroundBelow(myPos);
            bool fallingVoid = overVoid && (myPos.y < leaderPos.y - 2f || !BotGrounded(b));
            if (!fallingVoid && b.HasPrevY && dt > 0f)
            {
                float vy = (myPos.y - b.PrevY) / dt;
                fallingVoid = vy < -7f && myPos.y < leaderPos.y - 1.5f && !BotGrounded(b);
            }
            b.PrevY = myPos.y; b.HasPrevY = true;

            int hp = -1;
            try { hp = _mHealth != null ? (int)_mHealth.Invoke(b.Cpc, null) : -1; } catch { }
            if (hp == 0 && (fallingVoid || (myPos.y < leaderPos.y - 4f && !HasGroundBelow(myPos))))
            {
                // morreu de queda: reanima no lugar (padrao do mod solo)
                try { _mReviveBot?.Invoke(b.Cpc, null); } catch { }
                if (Time.time >= b.NextRescueLog)
                {
                    b.NextRescueLog = Time.time + 5f;
                    MeowgicBotsPlugin.Log.LogInfo("[Bots] " + b.Name + " morreu de queda - reanimado (sem instakill).");
                }
                return;
            }
            if (!fallingVoid || hp <= 0) return;

            Vector3 fwd = ((Component)_localPlayer).transform.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; else fwd.Normalize();
            Vector3 side = new Vector3(-fwd.z, 0f, fwd.x);
            Vector3 anchor = leaderPos + fwd * 1.5f + side * 1.5f;
            anchor.y = leaderPos.y;
            RaycastHit hit;
            Vector3 dest = Physics.Raycast(anchor + Vector3.up * 6f, Vector3.down, out hit, 12f)
                && Mathf.Abs(hit.point.y - leaderPos.y) <= 3f
                ? hit.point + Vector3.up * 1.2f
                : leaderPos + Vector3.up * 2f;
            try { b.Cpc.transform.position = dest; } catch { return; }
            b.JumpCommit = false;
            b.AxisLocal = Vector2.zero;
            b.NextJump = Time.time + 0.5f;
            if (Time.time >= b.NextRescueLog)
            {
                b.NextRescueLog = Time.time + 5f;
                MeowgicBotsPlugin.Log.LogInfo("[Bots] anti-queda: " + b.Name + " ia cair no vazio - resgatado para perto de voce.");
            }
        }

        static void JumpCheck(Bot b, Vector3 myPos, Vector3 fwd)
        {
            if (MeowgicBotsPlugin.PreciseParkour.Value) { PreciseJumpCheck(b, myPos, fwd); return; }
            bool human = MeowgicBotsPlugin.HumanLike.Value;
            if (human && b.NextJumpAt > 0f)
            {
                if (Time.time >= b.NextJumpAt) { b.NextJumpAt = 0f; DoJump(b); }
                return;
            }
            if (Time.time < b.NextJump) return;
            if (!Physics.Raycast(myPos + Vector3.up * 0.5f, fwd, 1.2f)) return;
            if (human)
            {
                if (UnityEngine.Random.value < 0.25f) { b.NextJump = Time.time + 0.6f; return; } // as vezes nao pula (tenta passar/encalha um pouco)
                b.NextJumpAt = Time.time + UnityEngine.Random.Range(0.12f, 0.35f);
            }
            else DoJump(b);
        }

        static void DoJump(Bot b)
        {
            b.NextJump = Time.time + 1f;
            try
            {
                var hj = AccessTools.Method(CpcType, "HandleJump");
                hj?.Invoke(b.Cpc, new object[] { true });
            }
            catch { }
        }

        static void MoveToward(Bot b, Vector3 target, Vector3 myPos)
        {
            Vector3 to = target - myPos; to.y = 0;
            float dist = to.magnitude;
            float stop = MeowgicBotsPlugin.FollowEnabled.Value ? 0.6f : 0.4f;
            if (dist <= stop) { b.AxisLocal = Vector2.zero; return; }
            Vector3 dir = to / dist;
            // parkour preciso desliga as imperfeicoes humanas do trajeto:
            // sem guarda de borda que trava, sem oscilacao de velocidade
            bool human = MeowgicBotsPlugin.HumanLike.Value && !MeowgicBotsPlugin.PreciseParkour.Value;
            // nao anda para fora de plataforma/borda (so no modo humanizado)
            if (human && dist > 1.2f)
            {
                Vector3 ahead = myPos + dir * 1.3f + Vector3.up * 1.0f;
                if (!Physics.Raycast(ahead, Vector3.down, 3f)) { b.AxisLocal = Vector2.zero; return; }
            }
            float wantYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            b.YawDeg = human ? TurnToward(b.YawDeg, wantYaw, true) : Mathf.LerpAngle(b.YawDeg, wantYaw, Mathf.Clamp01(Time.deltaTime * 5f));
            float mag = Mathf.Clamp01((dist - stop) / 2f) * MeowgicBotsPlugin.SpeedFactor.Value;
            if (human) mag *= 0.85f + 0.3f * (0.5f + 0.5f * Mathf.Sin(Time.time * 0.7f + b.OrbitAngle * 5f));
            b.AxisLocal = new Vector2(0f, Mathf.Clamp(mag, 0f, 1f));
            Vector3 fwd = Quaternion.Euler(0, b.YawDeg, 0) * Vector3.forward;
            JumpCheck(b, myPos, fwd);
        }

        static void CastAt(Bot b, object enemy)
        {
            try
            {
                var arr = _fFireballs != null ? _fFireballs.GetValue(b.Cpc) as Array : null;
                if (arr == null || arr.Length == 0) return;
                // escolhe magia ofensiva sem SupporterPack, com stamina suficiente
                float stamina = _fStamina != null ? (float)_fStamina.GetValue(b.Cpc) : 999f;
                var candidates = new List<int>();
                for (int i = 0; i < arr.Length; i++)
                {
                    var fb = arr.GetValue(i); if (fb == null) continue;
                    if (_supporterPackType != null && ((Component)fb).GetComponent(_supporterPackType) != null) continue;
                    int cost = 0;
                    var fSt = fb.GetType().GetField("stamina");
                    if (fSt != null) cost = (int)fSt.GetValue(fb);
                    if (stamina >= cost) candidates.Add(i);
                }
                if (candidates.Count == 0) return;
                int idx = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                var chosen = arr.GetValue(idx);
                int owner = _mGetNetworkId != null ? (int)_mGetNetworkId.Invoke(b.Cpc, null) : 0;
                Vector3 spawnPos = Pos(b.Cpc) + Vector3.up * 1.2f + Quaternion.Euler(0, b.YawDeg, 0) * Vector3.forward * 0.5f;
                Vector3 dir;
                string spellName = chosen.GetType().GetField("spell") != null ? (string)chosen.GetType().GetField("spell").GetValue(chosen) : "?";
                if (enemy != null)
                {
                    Vector3 aimPos = Pos(enemy) + Vector3.up * 0.5f;
                    dir = (aimPos - spawnPos).normalized;
                    if (MeowgicBotsPlugin.HumanLike.Value)
                    {
                        // antevisao parcial do alvo em movimento + erro de mira humano
                        float distE = Vector3.Distance(spawnPos, aimPos);
                        aimPos += b.TargetVel * (distE / 18f) * 0.6f;
                        dir = (aimPos - spawnPos).normalized;
                        float errYaw = UnityEngine.Random.Range(-1f, 1f) * MeowgicBotsPlugin.AimErrorDegrees.Value;
                        float errPitch = UnityEngine.Random.Range(-1f, 1f) * MeowgicBotsPlugin.AimErrorDegrees.Value * 0.5f;
                        dir = Quaternion.Euler(errPitch, errYaw, 0f) * dir;
                    }
                }
                else if (UnityEngine.Random.value < 0.3f)
                {
                    // sem alvo: chance de bot usar chapeu cosmetico em si mesmo
                    ApplyHat(b, chosen, spellName);
                    return;
                }
                else
                {
                    dir = (Quaternion.Euler(0, b.YawDeg, 0) * Vector3.forward + Vector3.up * 0.25f).normalized;
                }
                _mFireFireball?.Invoke(b.Cpc, new object[] { owner, idx, spawnPos, dir });
                int c2 = 0; var fc = chosen.GetType().GetField("stamina"); if (fc != null) c2 = (int)fc.GetValue(chosen);
                if (c2 > 0) _mAddStamina?.Invoke(b.Cpc, new object[] { -c2 });
                MeowgicBotsPlugin.Log.LogInfo("[Bots] " + b.Name + " conjurou '" + spellName + "'" + (enemy != null ? " no inimigo" : "") + ".");
            }
            catch (Exception ex)
            {
                MeowgicBotsPlugin.Log.LogWarning("[Bots] cast do bot falhou: " + ex.Message);
            }
        }

        static void ApplyHat(Bot b, object fireball, string spellName)
        {
            try
            {
                if (_activateHatType == null || _fHatName == null) return;
                var comp = ((Component)fireball).GetComponent(_activateHatType);
                if (comp == null) return;
                string hat = _fHatName.GetValue(comp) as string;
                if (string.IsNullOrEmpty(hat)) return;
                var m = AccessTools.Method(CpcType, "_ActivateHat");
                m?.Invoke(b.Cpc, new object[] { hat });
                MeowgicBotsPlugin.Log.LogInfo("[Bots] " + b.Name + " usou '" + spellName + "' em si (chapeu " + hat + ").");
            }
            catch { }
        }

        public static void ApplyBotMovement(object cpc)
        {
            if (cpc == null || !IsBot(cpc)) return;
            Bot b = null;
            foreach (var x in Bots) if (x.Cpc == cpc) { b = x; break; }
            if (b == null) return;
            if (_fMovement != null) _fMovement.SetValue(cpc, b.AxisLocal);
            if (_fActiveAxis != null) _fActiveAxis.SetValue(cpc, b.AxisLocal);
            if (_fTargetAxis != null) _fTargetAxis.SetValue(cpc, b.AxisLocal);
            if (_fTargetRotation != null)
            {
                var tr = (Vector2)_fTargetRotation.GetValue(cpc);
                _fTargetRotation.SetValue(cpc, new Vector2(0f, b.YawDeg));
            }
        }

        public static void ToggleRow(string label, ConfigEntry<bool> entry) { BotsGuiHelpers.ToggleRow(label, entry); }
        public static void SliderRow(string label, ConfigEntry<float> entry, float min, float max) { BotsGuiHelpers.SliderRow(label, entry, min, max); }

        // ------------------------------------------------------- painel lateral
        static readonly Dictionary<string, string> PtLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "dig the tunnel", "minerador" }, { "dress for tea", "traje formal" },
            { "dance with the cactus", "sombreiro" }, { "saddle the sunset", "caubói" },
            { "you are royal now", "realeza" }, { "you are royal", "realeza" },
            { "merry christmas", "feliz natal" }, { "fireball", "bola de fogo" },
            { "wand surprise me", "varinha surpresa" }, { "rich cat", "gato rico" },
            { "party time", "hora da festa" }, { "magic carpet", "tapete magico" },
            { "sky strike", "golpe do ceu" }, { "glow bug", "vaga-lume" },
            { "blaze shield", "escudo de fogo" }, { "pyro shield", "escudo de fogo" },
            { "magic arrow", "flecha magica" }, { "magnet lasso", "laco magnetico" },
            { "acid rain", "chuva acida" }, { "frost bite", "mordida gelada" },
            { "thunder orb", "orbe do trovao" }, { "blink", "piscar" },
            { "tornado", "tornado" },
        };

        static void RefreshPanel()
        {
            PanelLines.Clear();
            PanelProgress = "";
            PanelListening = "";
            if (_localPlayer == null) { PanelLines.Add("Entre numa partida para ver suas magias."); return; }
            try
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (_fUsedSpells != null)
                {
                    var list = _fUsedSpells.GetValue(_localPlayer) as System.Collections.IEnumerable;
                    if (list != null) foreach (var u in list) used.Add((string)u);
                }
                var arr = _fFireballs != null ? _fFireballs.GetValue(_localPlayer) as Array : null;
                int total = 0, got = 0;
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var fb = arr.GetValue(i); if (fb == null) continue;
                        string spell = fb.GetType().GetField("spell") != null ? (string)fb.GetType().GetField("spell").GetValue(fb) : null;
                        if (string.IsNullOrEmpty(spell)) continue;
                        total++;
                        bool has = used.Contains(spell.ToUpperInvariant()) || used.Contains(spell);
                        if (has) got++;
                        string pt; PtLabels.TryGetValue(spell, out pt);
                        PanelLines.Add((has ? "✓ " : "○ ") + spell + (pt != null ? " (" + pt + ")" : ""));
                    }
                }
                PanelProgress = "Coletadas: " + got + "/" + total + " magias";
                string[] util = { "fly", "stop", "push", "spark" };
                foreach (var u in util)
                    PanelLines.Add((used.Contains(u.ToUpperInvariant()) ? "✓ " : "○ ") + u + " (utilitaria)");
                try
                {
                    if (_mGetCurrentSpell != null) PanelListening = _mGetCurrentSpell.Invoke(null, null) as string;
                }
                catch { }
            }
            catch (Exception ex)
            {
                PanelLines.Add("Erro ao ler magias: " + ex.Message);
            }
        }
    }

    // --------------------------------------------------------------- HUD (IMGUI)
    public class BotHudBehaviour : MonoBehaviour
    {
        public static bool ToggleMenu;
        static Rect _menuRect = new Rect(120, 90, 430, 560);
        static Vector2 _panelScroll, _menuScroll;

        void OnGUI()
        {
            if (!MeowgicBotsPlugin.Enabled.Value) return;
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
                if (MeowgicBotsPlugin.ShowSpellsPanel.Value) DrawSpellsPanel();
                if (ToggleMenu) DrawConfigMenu();
            }
            finally
            {
                GUI.skin.label.fontSize = oldLabel;
                GUI.skin.button.fontSize = oldButton;
                GUI.skin.toggle.fontSize = oldToggle;
                GUI.skin.window.fontSize = oldWindow;
            }
        }

        void DrawSpellsPanel()
        {
            float w = Mathf.Clamp(Screen.width * 0.23f, 280f, 340f);
            float h = Mathf.Max(220f, Screen.height - 120f);
            var rect = new Rect(Screen.width - w - 10, 80, w, h);
            GUI.Window(991, rect, DrawSpellsContent, "Magias coletadas (KP+)");
        }

        void DrawSpellsContent(int id)
        {
            _panelScroll = GUILayout.BeginScrollView(_panelScroll);
            GUILayout.Label(BotsRuntime.PanelProgress);
            if (!string.IsNullOrEmpty(BotsRuntime.PanelListening))
                GUILayout.Label("Ouvindo: " + BotsRuntime.PanelListening);
            GUILayout.Space(6);
            foreach (var line in BotsRuntime.PanelLines) GUILayout.Label(line);
            GUILayout.Space(6);
            GUILayout.Label("Bots ativos: " + BotsRuntime.Bots.Count);
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        void DrawConfigMenu()
        {
            float w = Mathf.Clamp(Screen.width * 0.34f, 400f, 480f);
            float h = Mathf.Clamp(Screen.height * 0.82f, 500f, Screen.height - 24f);
            _menuRect.width = w; _menuRect.height = h;
            _menuRect.x = Mathf.Clamp(_menuRect.x, 8, Mathf.Max(8, Screen.width - w - 8));
            _menuRect.y = Mathf.Clamp(_menuRect.y, 8, Mathf.Max(8, Screen.height - h - 8));
            _menuRect = GUI.Window(992, _menuRect, DrawConfigContent, "Bots - Configuracao (Insert)");
        }

        void DrawConfigContent(int id)
        {
            _menuScroll = GUILayout.BeginScrollView(_menuScroll);
            GUILayout.Label("Bots companheiros (solo/coop como host)");
            BotsRuntime.ToggleRow("Manter contagem automatica", MeowgicBotsPlugin.AutoMaintain);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Bots alvo: " + MeowgicBotsPlugin.TargetBotCount.Value, GUILayout.Width(130));
            if (GUILayout.Button("-", GUILayout.Height(28))) { MeowgicBotsPlugin.TargetBotCount.Value = Mathf.Clamp(MeowgicBotsPlugin.TargetBotCount.Value - 1, 0, 3); BotsRuntime.ConfigDirty = true; }
            if (GUILayout.Button("+", GUILayout.Height(28))) { MeowgicBotsPlugin.TargetBotCount.Value = Mathf.Clamp(MeowgicBotsPlugin.TargetBotCount.Value + 1, 0, 3); BotsRuntime.ConfigDirty = true; }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Adicionar bot", GUILayout.Height(30))) BotsRuntime.SpawnBot();
            if (GUILayout.Button("Remover ultimo", GUILayout.Height(30))) BotsRuntime.RemoveLastBot();
            GUILayout.EndHorizontal();

            GUILayout.Label("Bots agora: " + BotsRuntime.Bots.Count);
            int removeIdx = -1;
            for (int i = 0; i < BotsRuntime.Bots.Count; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(BotsRuntime.Bots[i].Name);
                if (GUILayout.Button("Remover", GUILayout.Height(26))) removeIdx = i;
                GUILayout.EndHorizontal();
            }
            if (removeIdx >= 0) BotsRuntime.RemoveBot(BotsRuntime.Bots[removeIdx]);

            GUILayout.Space(8);
            BotsRuntime.ToggleRow("Seguir o lider", MeowgicBotsPlugin.FollowEnabled);
            BotsRuntime.SliderRow("Distancia de seguir (m)", MeowgicBotsPlugin.FollowDistance, 1f, 8f);
            BotsRuntime.SliderRow("Raio de passeio (m)", MeowgicBotsPlugin.WanderRadius, 2f, 15f);
            BotsRuntime.SliderRow("Velocidade dos bots", MeowgicBotsPlugin.SpeedFactor, 0.3f, 1.5f);
            BotsRuntime.ToggleRow("Bots conjuram magias", MeowgicBotsPlugin.CastingEnabled);
            BotsRuntime.SliderRow("Intervalo entre casts (s)", MeowgicBotsPlugin.CastInterval, 2f, 30f);
            BotsRuntime.SliderRow("Alcance de cast (m)", MeowgicBotsPlugin.CastRange, 5f, 60f);
            BotsRuntime.SliderRow("Chance de cast (%)", MeowgicBotsPlugin.CastChance, 0f, 100f);
            BotsRuntime.SliderRow("Regen dos bots (%/s)", MeowgicBotsPlugin.BotRegenPercent, 0f, 5f);
            BotsRuntime.ToggleRow("IA humanizada (mira/reacao/strafe)", MeowgicBotsPlugin.HumanLike);
            BotsRuntime.ToggleRow("Parkour preciso (pulos certos em escadas/quebra-cabecas)", MeowgicBotsPlugin.PreciseParkour);
            if (MeowgicBotsPlugin.HumanLike.Value)
            {
                BotsRuntime.SliderRow("Erro de mira (+/- graus)", MeowgicBotsPlugin.AimErrorDegrees, 0f, 15f);
                BotsRuntime.SliderRow("Velocidade de virada (graus/s)", MeowgicBotsPlugin.TurnSpeedDegPerSec, 60f, 360f);
                BotsRuntime.SliderRow("Tempo mirando ate conjurar (s)", MeowgicBotsPlugin.AimSettleSeconds, 0f, 1.5f);
            }
            BotsRuntime.ToggleRow("Painel lateral de magias", MeowgicBotsPlugin.ShowSpellsPanel);
            BotsRuntime.ToggleRow("Aparencia aleatoria dos bots", MeowgicBotsPlugin.RandomizeAppearance);
            BotsRuntime.ToggleRow("Forcar bots visiveis (layer 0, 3a pessoa)", MeowgicBotsPlugin.ForceBotVisible);

            GUILayout.Space(8);
            if (GUILayout.Button("Fechar (Insert)", GUILayout.Height(30))) ToggleMenu = false;
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }
    }

    internal static class BotsGuiHelpers
    {
        public static void ToggleRow(string label, ConfigEntry<bool> entry)
        {
            bool v = GUILayout.Toggle(entry.Value, " " + label);
            if (v != entry.Value) { entry.Value = v; BotsRuntime.ConfigDirty = true; }
        }
        public static void SliderRow(string label, ConfigEntry<float> entry, float min, float max)
        {
            GUILayout.Label(label + ": " + entry.Value.ToString("0.0"));
            float v = GUILayout.HorizontalSlider(entry.Value, min, max, GUILayout.Height(24));
            if (Math.Abs(v - entry.Value) > 0.001f) { entry.Value = v; BotsRuntime.ConfigDirty = true; }
        }
    }

}
