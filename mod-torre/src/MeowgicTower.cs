// MeowgicTower - modo "torre infinita" (andares) sobre a progressao do jogo.
//
// Como funciona (engenharia reversa de Assembly-CSharp.dll):
//   * Ao completar uma expedicao, o HotAirBalloon chama GameLogic.NextLevel()/
//     NextNote() + NewSeed() no servidor e soma LootModeActivation.rewardGold.
//     Depois da campanha (5 levels), GetLevel() cicla os 2 levels random -
//     ou seja, a progressao ja e infinita; este mod a transforma em andares.
//   * Andar = ativacao de um level (GeneratorPathBuilder.OnEnable, 1x por
//     expedicao pelo balao). A cada andar: escala MaxEnemies/EnemyDistance do
//     builder e lengthMin/Max dos GeneratorPath (originais capturados na 1a
//     ativacao e restaurados a cada andar, como no mod procedural).
//   * Recompensa: prefixo em HotAirBalloon._StartLooting multiplica
//     rewardGold do LootModeActivation pelo fator do andar (antes do AddMoney).
//   * Morte (hp cai p/ <=0, poll no ActiveUpdate) encerra a run: salva o
//     recorde (BestFloor no .cfg) e a proxima expedicao volta ao andar 1.
//   * PVP fica de fora (GameLogic.PVP()).
//
// Coop: andar e seed/level sao NetworkVariables (sincronizam); os parametros
// de geracao (inimigos/comprimento) sao locais por cliente - todos precisam
// do mod com a mesma config, como no mod procedural. O ouro multiplicado so
// conta no servidor (onde AddMoney roda); clientes devem ter o mod p/ valor igual.

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MeowgicTower
{
    [BepInPlugin(PluginGuid, "Meowgic - Torre Infinita (Andares)", PluginVersion)]
    public class MeowgicTowerPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.torre";
        public const string PluginVersion = "1.2.0";

        internal static ManualLogSource Log;
        internal static MeowgicTowerPlugin PluginInstance;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<KeyboardShortcut> KeyMenu;
        internal static ConfigEntry<bool> ShowHud;
        internal static ConfigEntry<int> EnemiesPerFloor;
        internal static ConfigEntry<float> EnemyDistanceShrinkPerFloor;
        internal static ConfigEntry<float> LengthGrowthPerFloor;
        internal static ConfigEntry<float> GoldPerFloor;
        internal static ConfigEntry<int> MaxEnemiesCap;
        internal static ConfigEntry<int> BestFloor;
        internal static ConfigEntry<float> MinEnemyDistance;
        internal static ConfigEntry<bool> ShopEnabled;
        internal static ConfigEntry<int> ShopEveryFloors;
        internal static ConfigEntry<float> ShopPriceScale;
        internal static ConfigEntry<float> PriceMultiplier;
        internal static ConfigEntry<KeyboardShortcut> KeyShop;

        void Awake()
        {
            PluginInstance = this;
            Log = Logger;
            Enabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o modo torre inteiro.");
            KeyMenu = Config.Bind("Interface", "ToggleMenuKey", new KeyboardShortcut(KeyCode.F8),
                "Tecla que abre/fecha o menu da torre.");
            ShowHud = Config.Bind("Interface", "ShowHud", true, "Mostra HUD com andar atual e recorde.");
            EnemiesPerFloor = Config.Bind("Escalamento", "EnemiesPerFloor", 5,
                "MaxEnemies do builder ganha +isto por andar acima do primeiro (respeitando MaxEnemiesCap).");
            EnemyDistanceShrinkPerFloor = Config.Bind("Escalamento", "EnemyDistanceShrinkPerFloor", 1f,
                "EnemyDistance diminui isto (m) por andar (minimo 10m).");
            LengthGrowthPerFloor = Config.Bind("Escalamento", "LengthGrowthPerFloor", 0.05f,
                "Comprimento dos caminhos multiplicado por (1 + isto*(andar-1)), teto 3x.");
            GoldPerFloor = Config.Bind("Escalamento", "GoldPerFloor", 0.25f,
                "Recompensa de ouro multiplica por (1 + isto*(andar-1)), teto 20x.");
            MaxEnemiesCap = Config.Bind("Escalamento", "MaxEnemiesCap", 300, "Teto de MaxEnemies por andar.");
            BestFloor = Config.Bind("Recorde", "BestFloor", 0, "Maior andar alcancado (salvo automaticamente).");
            MinEnemyDistance = Config.Bind("Escalamento", "EnemyMinDistanceMeters", 25f,
                "Piso do raio de ativacao dos mobs (EnemyDistance nunca cai abaixo disto). Abaixo de ~20m os inimigos piscam para dentro/fora da tela e renascem com vida cheia ao recuar.");
            ShopEnabled = Config.Bind("Loja", "Enabled", true,
                "Loja de buffs temporários (30s-2min) que aparece ao comecar um andar multiplo de ShopEveryFloors. Precos em ouro (GameLogic.GetMoney/AddMoney).");
            ShopEveryFloors = Config.Bind("Loja", "EveryNFloors", 10, "A loja abre sozinha a cada N andares (10, 20, 30...).");
            KeyShop = Config.Bind("Loja", "ToggleShopKey", new KeyboardShortcut(KeyCode.Home),
                "Tecla que abre/fecha a loja (so no andar em que ela apareceu).");
            ShopPriceScale = Config.Bind("Loja", "PriceScalePerTier", 0.5f,
                "Aumento de preco por tier de 10 andares: andar 10 = x1,0; 20 = x1,5; 30 = x2,0 (preco = base x (1 + tier x isto)).");
            PriceMultiplier = Config.Bind("Loja", "PriceMultiplier", 1f, "Multiplica todos os precos da loja.");

            var harmony = new Harmony(PluginGuid);
            try
            {
                TowerPatches.PatchAll(harmony);
                Log.LogInfo("[Torre] patches aplicados (GeneratorPathBuilder.OnEnable, HotAirBalloon._StartLooting, ActiveUpdate, GeneratedEnemy.Create/Clear).");
            }
            catch (Exception ex)
            {
                Log.LogError("[Torre] falha ao aplicar patches: " + ex);
            }
            Log.LogInfo("[Torre] carregado. F8 = menu. A cada expedicao o andar sobe e os inimigos/recompensa escalam; morrer encerra a run (recorde salvo). Loja de buffs temporarios a cada 10 andares (Home abre/fecha; precos em ouro).");
        }

        // HUD/menu ficam em TowerHudBehaviour (grudado no jogador): o Update/OnGUI
        // do plugin BepInEx para de rodar apos a troca de cena neste jogo.

    }

    // HUD + menu grudados no jogador (dirigidos pelo ActiveUpdate via Tick)
    public class TowerHudBehaviour : MonoBehaviour
    {
        public static bool ToggleMenu;
        public static bool ToggleShop;
        static Rect _menuRect = new Rect(150, 90, 440, 470);
        static Rect _shopRect = new Rect(150, 90, 520, 560);
        static Vector2 _scroll, _shopScroll;

        void OnGUI()
        {
            if (!MeowgicTowerPlugin.Enabled.Value) return;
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
                if (MeowgicTowerPlugin.ShowHud.Value && TowerRuntime.RunActive)
                {
                    var r = new Rect(10, 10, 300, 34);
                    GUI.Box(r, "TORRE — Andar " + TowerRuntime.Floor + "  (recorde: " + MeowgicTowerPlugin.BestFloor.Value + ")");
                    var buffLines = TowerRuntime.ActiveBuffLines();
                    if (buffLines.Count > 0)
                    {
                        var rb = new Rect(10, 48, 300, 26f * buffLines.Count + 8f);
                        GUI.Box(rb, string.Join("\n", buffLines.ToArray()));
                    }
                }
                string t = TowerRuntime.ToastText;
                if (!string.IsNullOrEmpty(t) && Time.time <= TowerRuntime.ToastUntil)
                {
                    var tr = new Rect(Screen.width / 2f - 320, Screen.height - 110, 640, 34);
                    GUI.Box(tr, t);
                }
                if (ToggleMenu) DrawMenu();
                if (ToggleShop && MeowgicTowerPlugin.ShopEnabled.Value) DrawShop();
            }
            finally
            {
                GUI.skin.label.fontSize = oldLabel;
                GUI.skin.button.fontSize = oldButton;
                GUI.skin.toggle.fontSize = oldToggle;
                GUI.skin.window.fontSize = oldWindow;
            }
        }

        void DrawMenu()
        {
            float w = Mathf.Clamp(Screen.width * 0.34f, 400f, 490f);
            float h = Mathf.Clamp(Screen.height * 0.8f, 480f, Screen.height - 24f);
            _menuRect.width = w; _menuRect.height = h;
            _menuRect.x = Mathf.Clamp(_menuRect.x, 8, Mathf.Max(8, Screen.width - w - 8));
            _menuRect.y = Mathf.Clamp(_menuRect.y, 8, Mathf.Max(8, Screen.height - h - 8));
            _menuRect = GUI.Window(994, _menuRect, DrawContent, "Torre Infinita (F8)");
        }

        void DrawContent(int id)
        {
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("Andar atual: " + (TowerRuntime.RunActive ? TowerRuntime.Floor.ToString() : "- (run nao iniciada)"));
            GUILayout.Label("Recorde: " + MeowgicTowerPlugin.BestFloor.Value);
            GUILayout.Space(6);
            TowerRuntime.ToggleRow("Mostrar HUD do andar", MeowgicTowerPlugin.ShowHud);
            TowerRuntime.IntSliderRow("Inimigos +/andar", MeowgicTowerPlugin.EnemiesPerFloor, 0, 20);
            TowerRuntime.SliderRow("EnemyDistance -m/andar", MeowgicTowerPlugin.EnemyDistanceShrinkPerFloor, 0f, 3f);
            TowerRuntime.SliderRow("EnemyDistance minima (anti pop-in)", MeowgicTowerPlugin.MinEnemyDistance, 10f, 45f);
            TowerRuntime.SliderRow("Crescimento comprimento/andar", MeowgicTowerPlugin.LengthGrowthPerFloor, 0f, 0.3f);
            TowerRuntime.SliderRow("Ouro +/andar (multiplicador)", MeowgicTowerPlugin.GoldPerFloor, 0f, 1f);
            TowerRuntime.IntSliderRow("Teto MaxEnemies", MeowgicTowerPlugin.MaxEnemiesCap, 50, 600);
            GUILayout.Space(8);
            GUILayout.Space(4);
            TowerRuntime.ToggleRow("Loja de buffs a cada 10 andares", MeowgicTowerPlugin.ShopEnabled);
            TowerRuntime.IntSliderRow("Loja a cada N andares", MeowgicTowerPlugin.ShopEveryFloors, 1, 25);
            TowerRuntime.SliderRow("Escala de preco por tier (10 andares)", MeowgicTowerPlugin.ShopPriceScale, 0f, 2f);
            TowerRuntime.SliderRow("Multiplicador de precos", MeowgicTowerPlugin.PriceMultiplier, 0.2f, 3f);
            if (GUILayout.Button(TowerRuntime.ShopAvailableNow() ? "Abrir loja de buffs deste andar" : "Loja de buffs: so nos andares 10, 20, 30... (atual: " + TowerRuntime.Floor + ")", GUILayout.Height(32)))
            {
                if (TowerRuntime.ShopAvailableNow()) ToggleShop = true;
                else TowerRuntime.ShowToast("A loja aparece ao comecar os andares " + MeowgicTowerPlugin.ShopEveryFloors.Value + ", " + (MeowgicTowerPlugin.ShopEveryFloors.Value * 2) + ", " + (MeowgicTowerPlugin.ShopEveryFloors.Value * 3) + "...", 4f);
            }
            if (GUILayout.Button("Reiniciar run (volta ao andar 1)", GUILayout.Height(32)))
                TowerRuntime.ResetRun("menu");
            if (GUILayout.Button("Fechar (F8)", GUILayout.Height(30))) ToggleMenu = false;
            GUILayout.Space(4);
            GUILayout.Label("Morrer encerra a run: a proxima expedicao comeca no andar 1 (recorde fica salvo). Em coop, todos precisam do mod com a mesma config.");
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        void DrawShop()
        {
            float w = Mathf.Clamp(Screen.width * 0.36f, 420f, 560f);
            float h = Mathf.Clamp(Screen.height * 0.85f, 460f, Screen.height - 24f);
            _shopRect.width = w; _shopRect.height = h;
            _shopRect.x = Mathf.Clamp(_shopRect.x, 8, Mathf.Max(8, Screen.width - w - 8));
            _shopRect.y = Mathf.Clamp(_shopRect.y, 8, Mathf.Max(8, Screen.height - h - 8));
            _shopRect = GUI.Window(995, _shopRect, id =>
            {
                int money = TowerRuntime.ReadMoney();
                GUILayout.Label("Andar " + TowerRuntime.Floor + "  •  Ouro disponível: " + money);
                GUILayout.Label("Buffs temporários (30s–2min). Recomprar renova a duração. Home/F8 fecha.");
                GUILayout.Space(4);
                _shopScroll = GUILayout.BeginScrollView(_shopScroll);
                foreach (var def in TowerRuntime.BuffDefs)
                {
                    int price = TowerRuntime.PriceFor(def);
                    float left = TowerRuntime.BuffRemaining(def.Id);
                    GUILayout.Label(def.Name + (left > 0f ? "  [ATIVA " + Mathf.CeilToInt(left) + "s]" : "") + "  —  " + def.Duration + "s");
                    GUILayout.Label(def.Desc);
                    GUI.enabled = money >= price;
                    if (GUILayout.Button("Comprar por " + price + " de ouro", GUILayout.Height(30)))
                        TowerRuntime.TryBuy(def.Id);
                    GUI.enabled = true;
                    GUILayout.Space(6);
                }
                GUILayout.EndScrollView();
                if (GUILayout.Button("Sair da loja", GUILayout.Height(30))) ToggleShop = false;
                GUI.DragWindow(new Rect(0, 0, 10000, 22));
            }, "Loja de Buffs (andar " + TowerRuntime.Floor + ")");
        }
    }

    // --------------------------------------------------------------- patches
    internal static class TowerPatches
    {
        public static void PatchAll(Harmony harmony)
        {
            TowerRuntime.GameLogicType = TowerRuntime.FindType("GameLogic");

            var cpc = TowerRuntime.FindType("ControllerPlayerCharacter");
            var active = cpc != null ? AccessTools.Method(cpc, "ActiveUpdate") : null;
            if (active != null) harmony.Patch(active, postfix: new HarmonyMethod(typeof(TowerPatches), nameof(ActiveUpdatePostfix)));

            var builder = TowerRuntime.FindType("GeneratorPathBuilder");
            var onEnable = builder != null ? AccessTools.Method(builder, "OnEnable") : null;
            if (onEnable != null) harmony.Patch(onEnable, prefix: new HarmonyMethod(typeof(TowerPatches), nameof(BuilderOnEnablePrefix)));

            var balloon = TowerRuntime.FindType("HotAirBalloon");
            var startLooting = balloon != null ? AccessTools.Method(balloon, "_StartLooting") : null;
            if (startLooting != null) harmony.Patch(startLooting, prefix: new HarmonyMethod(typeof(TowerPatches), nameof(StartLootingPrefix)));

            // Spawn de mobs: inimigo ferido nao e destruido ao sair do raio
            // (o vanilla Clear() o apagava e ele renascia com vida cheia).
            var genEnemy = TowerRuntime.FindType("GeneratedEnemy");
            if (genEnemy != null)
            {
                var clearM = AccessTools.Method(genEnemy, "Clear");
                if (clearM != null) harmony.Patch(clearM, prefix: new HarmonyMethod(typeof(TowerPatches), nameof(GeneratedEnemyClearPrefix)));
                var createM = AccessTools.Method(genEnemy, "Create");
                if (createM != null) harmony.Patch(createM, postfix: new HarmonyMethod(typeof(TowerPatches), nameof(GeneratedEnemyCreatePostfix)));
            }
        }

        public static void ActiveUpdatePostfix()
        {
            if (!MeowgicTowerPlugin.Enabled.Value) return;
            TowerRuntime.Tick();
        }

        public static void BuilderOnEnablePrefix(object __instance)
        {
            if (!MeowgicTowerPlugin.Enabled.Value) return;
            try { TowerRuntime.BeginFloorAndScale(__instance); } catch { }
        }

        public static void StartLootingPrefix(int __0)
        {
            if (!MeowgicTowerPlugin.Enabled.Value) return;
            try { TowerRuntime.ScaleReward(__0); } catch { }
        }

        public static bool GeneratedEnemyClearPrefix(object __instance)
        {
            if (!MeowgicTowerPlugin.Enabled.Value) return true;
            try { return TowerRuntime.ShouldKeepDamagedEnemy(__instance); }
            catch { return true; }
        }

        public static void GeneratedEnemyCreatePostfix(object __instance)
        {
            if (!MeowgicTowerPlugin.Enabled.Value) return;
            try { TowerRuntime.RecordEnemyFullHp(__instance); } catch { }
        }
    }

    // --------------------------------------------------------------- runtime
    internal static class TowerRuntime
    {
        public static Type GameLogicType;
        static Type _charBase, _pathType, _syncType, _lootType;
        static MethodInfo _mActivePlayer, _mHealth, _mPVP, _mSyncFind;
        static MethodInfo _mGetMoney, _mAddMoney, _mSetHealth;
        static FieldInfo _fBMaxEnemies, _fBEnemyDistance, _fBSequence, _fBStart, _fBPathsArr, _fBEnd;
        static FieldInfo _fPLengthMin, _fPLengthMax;
        static FieldInfo _fRewardGold;
        static FieldInfo _fFireballs, _fDefaultHealth, _fWalkSpeed, _fSprintSpeed, _fSprintSpeedJump;
        static FieldInfo _fStaminaRecover, _fSprintStaminaRecover, _fMaxMagicStamina, _fStamina;
        static MethodInfo _mCbHealth;
        static FieldInfo _fGenInstance;
        static bool _cached;
        static object _lastCountedBuilder;
        static float _lastCountedAt = -100f;
        static readonly Dictionary<int, Component> _builderRefs = new Dictionary<int, Component>();
        static readonly Dictionary<int, Component> _pathRefs = new Dictionary<int, Component>();
        static readonly Dictionary<int, int> _enemyFullHp = new Dictionary<int, int>();
        static readonly HashSet<int> _enemySkipLogged = new HashSet<int>();

        public static bool RunActive;
        public static int Floor = 1;
        static bool _justDied;
        static int _prevHp = 100;
        static object _localPlayer;
        static int _lastTickFrame = -1;

        public static string ToastText = "";
        public static float ToastUntil;
        public static bool ConfigDirty;

        static readonly Dictionary<int, object[]> _builderOriginals = new Dictionary<int, object[]>();
        static readonly Dictionary<int, object[]> _pathOriginals = new Dictionary<int, object[]>();
        static readonly Dictionary<int, int> _rewardOriginals = new Dictionary<int, int>();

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
            if (GameLogicType == null) GameLogicType = FindType("GameLogic");
            _charBase = FindType("CharacterBase");
            _pathType = FindType("GeneratorPath");
            _syncType = FindType("NetworkSimpleTransformSync");
            _lootType = FindType("LootModeActivation");
            var cpc = FindType("ControllerPlayerCharacter");
            var builderType = FindType("GeneratorPathBuilder");
            if (GameLogicType != null) _mPVP = AccessTools.Method(GameLogicType, "PVP");
            if (_charBase != null)
            {
                _mActivePlayer = AccessTools.Method(_charBase, "ActivePlayer");
                _mCbHealth = AccessTools.Method(_charBase, "Health");
            }
            var genEnemyType = FindType("GeneratedEnemy");
            if (genEnemyType != null) _fGenInstance = AccessTools.Field(genEnemyType, "instance");
            if (cpc != null)
            {
                _mHealth = AccessTools.Method(cpc, "Health");
                _mSetHealth = AccessTools.Method(cpc, "SetHealth");
                _fFireballs = AccessTools.Field(cpc, "fireballs");
                _fDefaultHealth = AccessTools.Field(cpc, "defaultHealth");
                _fWalkSpeed = AccessTools.Field(cpc, "walkSpeed");
                _fSprintSpeed = AccessTools.Field(cpc, "sprintSpeed");
                _fSprintSpeedJump = AccessTools.Field(cpc, "sprintSpeedJump");
                _fStaminaRecover = AccessTools.Field(cpc, "staminaRecover");
                _fSprintStaminaRecover = AccessTools.Field(cpc, "sprintStaminaRecover");
                _fMaxMagicStamina = AccessTools.Field(cpc, "maxMagicStamina");
                _fStamina = AccessTools.Field(cpc, "stamina");
            }
            if (GameLogicType != null)
            {
                _mGetMoney = AccessTools.Method(GameLogicType, "GetMoney");
                _mAddMoney = AccessTools.Method(GameLogicType, "AddMoney");
            }
            if (_syncType != null) _mSyncFind = AccessTools.Method(_syncType, "Find");
            if (builderType != null)
            {
                _fBMaxEnemies = AccessTools.Field(builderType, "MaxEnemies");
                _fBEnemyDistance = AccessTools.Field(builderType, "EnemyDistance");
                _fBSequence = AccessTools.Field(builderType, "sequence");
                _fBStart = AccessTools.Field(builderType, "start");
                _fBPathsArr = AccessTools.Field(builderType, "paths");
                _fBEnd = AccessTools.Field(builderType, "end");
            }
            if (_pathType != null)
            {
                _fPLengthMin = AccessTools.Field(_pathType, "lengthMin");
                _fPLengthMax = AccessTools.Field(_pathType, "lengthMax");
            }
            if (_lootType != null) _fRewardGold = AccessTools.Field(_lootType, "rewardGold");
            MeowgicTowerPlugin.Log.LogInfo("[Torre] tipos: GameLogic=" + (GameLogicType != null) +
                " Builder=" + (builderType != null) + " Path=" + (_pathType != null) +
                " SyncFind=" + (_mSyncFind != null) + " RewardGold=" + (_fRewardGold != null) + ".");
        }

        static bool IsPVP()
        {
            try { return _mPVP != null && (bool)_mPVP.Invoke(null, null); } catch { return false; }
        }

        public static void ShowToast(string text, float seconds)
        {
            ToastText = text;
            ToastUntil = Time.time + seconds;
        }

        public static void ResetRun(string via)
        {
            RunActive = false;
            _justDied = false;
            Floor = 1;
            ShowToast("Run reiniciada (via " + via + ") — proxima expedicao e o andar 1.", 4f);
            MeowgicTowerPlugin.Log.LogInfo("[Torre] run reiniciada via " + via + ".");
        }

        public static void Tick()
        {
            if (Time.frameCount == _lastTickFrame) return;
            _lastTickFrame = Time.frameCount;
            try { TickInner(); }
            catch (Exception ex) { MeowgicTowerPlugin.Log.LogWarning("[Torre] tick erro: " + ex.Message); }
        }

        static void TickInner()
        {
            Cache();
            if (MeowgicTowerPlugin.KeyMenu != null && MeowgicTowerPlugin.KeyMenu.Value.IsDown())
                TowerHudBehaviour.ToggleMenu = !TowerHudBehaviour.ToggleMenu;
            object p = null;
            try { p = _mActivePlayer != null ? _mActivePlayer.Invoke(null, null) : null; } catch { }
            bool changed = !ReferenceEquals(p, _localPlayer);
            _localPlayer = p;
            if (p != null && changed)
            {
                ClearAllBuffs(false); // instancia nova = valores padrao do prefab; nada a reverter
                _prevHp = ReadHp(p);
                AttachHud(p);
            }
            try
            {
                if (MeowgicTowerPlugin.KeyShop != null && MeowgicTowerPlugin.KeyShop.Value.IsDown())
                {
                    if (ShopAvailableNow()) TowerHudBehaviour.ToggleShop = !TowerHudBehaviour.ToggleShop;
                    else ShowToast("A loja de buffs so aparece nos andares " + MeowgicTowerPlugin.ShopEveryFloors.Value + ", " + (MeowgicTowerPlugin.ShopEveryFloors.Value * 2) + ", " + (MeowgicTowerPlugin.ShopEveryFloors.Value * 3) + "...", 4f);
                }
            }
            catch { }
            TickBuffs(Time.deltaTime);

            if (p != null && RunActive && !_justDied)
            {
                int hp = ReadHp(p);
                if (_prevHp > 0 && hp <= 0) OnRunDeath();
                _prevHp = hp;
            }
            if (ConfigDirty)
            {
                ConfigDirty = false;
                try { MeowgicTowerPlugin.PluginInstance.Config.Save(); } catch { }
            }
        }

        static void AttachHud(object player)
        {
            try
            {
                var comp = (Component)player;
                if (comp.GetComponent<TowerHudBehaviour>() == null)
                    comp.gameObject.AddComponent<TowerHudBehaviour>();
            }
            catch (Exception ex) { MeowgicTowerPlugin.Log.LogWarning("[Torre] falha ao anexar HUD: " + ex.Message); }
        }

        static int ReadHp(object player)
        {
            try { return _mHealth != null ? (int)_mHealth.Invoke(player, null) : 100; } catch { return 100; }
        }

        static void OnRunDeath()
        {
            ClearAllBuffs(true);
            TowerHudBehaviour.ToggleShop = false;
            int reached = Floor;
            if (reached > MeowgicTowerPlugin.BestFloor.Value)
            {
                MeowgicTowerPlugin.BestFloor.Value = reached;
                ConfigDirty = true;
            }
            RunActive = false;
            Floor = 1;
            _justDied = true;
            ShowToast("Run encerrada no andar " + reached + "! Recorde: " + MeowgicTowerPlugin.BestFloor.Value +
                ". A proxima expedicao volta ao andar 1.", 6f);
            MeowgicTowerPlugin.Log.LogInfo("[Torre] morte no andar " + reached + " — run encerrada (recorde " +
                MeowgicTowerPlugin.BestFloor.Value + ").");
        }

        // ---- andar + escalamento -------------------------------------------
        static void SetField(FieldInfo f, object inst, object value)
        {
            try { f?.SetValue(inst, value); } catch { }
        }

        static int GetInt(FieldInfo f, object inst)
        {
            try { return f != null ? (int)f.GetValue(inst) : 0; } catch { return 0; }
        }

        static float GetFloat(FieldInfo f, object inst)
        {
            try { return f != null ? (float)f.GetValue(inst) : 0f; } catch { return 0f; }
        }

        public static void BeginFloorAndScale(object builder)
        {
            Cache();
            if (IsPVP()) return;
            var comp = builder as Component;
            if (comp == null) return;

            if (_justDied)
            {
                _justDied = false;
                Floor = 1;
                RunActive = true;
                MeowgicTowerPlugin.Log.LogInfo("[Torre] nova run iniciada apos a morte — andar 1.");
            }
            else if (!RunActive)
            {
                RunActive = true;
                Floor = 1;
                MeowgicTowerPlugin.Log.LogInfo("[Torre] run iniciada — andar 1 ('" + comp.gameObject.name + "').");
            }
            else if (_lastCountedBuilder != null && ReferenceEquals(builder, _lastCountedBuilder)
                     && Time.time - _lastCountedAt < 10f)
            {
                // mesmo builder re-ligado em seguida (rebuild da mesma fase):
                // nao e um andar novo - so reaplica o escalamento atual.
                MeowgicTowerPlugin.Log.LogInfo("[Torre] builder re-ligado na mesma fase (andar " + Floor + " mantido).");
            }
            else
            {
                Floor++;
                ShowToast("Andar " + Floor + "!", 3f);
            }
            _lastCountedBuilder = builder;
            _lastCountedAt = Time.time;
            if (Floor > MeowgicTowerPlugin.BestFloor.Value)
            {
                MeowgicTowerPlugin.BestFloor.Value = Floor;
                ConfigDirty = true;
            }

            int bid = comp.GetInstanceID();
            object[] orig;
            Component storedBuilder;
            if (!_builderOriginals.TryGetValue(bid, out orig)
                || !_builderRefs.TryGetValue(bid, out storedBuilder) || storedBuilder == null)
            {
                // ID reusado por um builder novo apos a troca de cena: os
                // "originais" guardados eram de outro objeto - recaptura.
                orig = new object[] { GetInt(_fBMaxEnemies, builder), GetFloat(_fBEnemyDistance, builder) };
                _builderOriginals[bid] = orig;
                _builderRefs[bid] = comp;
            }
            int origEnemies = (int)orig[0];
            float origDist = (float)orig[1];
            int enemies = Mathf.Min(origEnemies + (Floor - 1) * MeowgicTowerPlugin.EnemiesPerFloor.Value,
                MeowgicTowerPlugin.MaxEnemiesCap.Value);
            float minDistCfg = MeowgicTowerPlugin.MinEnemyDistance != null ? MeowgicTowerPlugin.MinEnemyDistance.Value : 25f;
            float distFloor = Mathf.Min(minDistCfg, origDist);
            float dist = Mathf.Clamp(origDist - (Floor - 1) * MeowgicTowerPlugin.EnemyDistanceShrinkPerFloor.Value, distFloor, origDist);
            SetField(_fBMaxEnemies, builder, enemies);
            SetField(_fBEnemyDistance, builder, dist);

            float lenFactor = Mathf.Min(1f + (Floor - 1) * MeowgicTowerPlugin.LengthGrowthPerFloor.Value, 3f);
            int scaledPaths = 0;
            foreach (var path in CollectPaths(builder))
            {
                int pid = path.GetInstanceID();
                object[] porig;
                Component storedPath;
                if (!_pathOriginals.TryGetValue(pid, out porig)
                    || !_pathRefs.TryGetValue(pid, out storedPath) || storedPath == null)
                {
                    porig = new object[] { GetInt(_fPLengthMin, path), GetInt(_fPLengthMax, path) };
                    _pathOriginals[pid] = porig;
                    _pathRefs[pid] = path;
                }
                int mn = (int)porig[0], mx = (int)porig[1];
                int nMn = mn > 0 ? Mathf.Max(1, Mathf.RoundToInt(mn * lenFactor)) : mn;
                int nMx = mx > 0 ? Mathf.Max(nMn, Mathf.RoundToInt(mx * lenFactor)) : mx;
                SetField(_fPLengthMin, path, nMn);
                SetField(_fPLengthMax, path, nMx);
                scaledPaths++;
            }

            if (ShopAvailableNow())
            {
                TowerHudBehaviour.ToggleShop = true;
                ShowToast("A loja de buffs chegou no andar " + Floor + "! Buffs temporarios por ouro (Home abre/fecha).", 6f);
                MeowgicTowerPlugin.Log.LogInfo("[Torre] loja de buffs aberta no andar " + Floor + " (ouro atual: " + ReadMoney() + ").");
            }

            MeowgicTowerPlugin.Log.LogInfo("[Torre] andar " + Floor + " ('" + comp.gameObject.name + "'): MaxEnemies " +
                origEnemies + "->" + enemies + ", EnemyDistance " + origDist.ToString("0") + "->" + dist.ToString("0") +
                ", lengthFactor=" + lenFactor.ToString("0.00") + " (paths=" + scaledPaths + ").");
        }

        static List<Component> CollectPaths(object builder)
        {
            var list = new List<Component>();
            var seen = new HashSet<int>();
            Action<object> addPath = o =>
            {
                var c = o as Component;
                if (c != null && seen.Add(c.GetInstanceID())) list.Add(c);
            };
            try
            {
                var seq = _fBSequence != null ? _fBSequence.GetValue(builder) as Array : null;
                if (seq != null)
                {
                    foreach (var entry in seq)
                    {
                        if (entry == null) continue;
                        var fPath = entry.GetType().GetField("path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        var arr = fPath != null ? fPath.GetValue(entry) as Array : null;
                        if (arr != null) foreach (var p in arr) addPath(p);
                    }
                }
                foreach (var f in new[] { _fBStart, _fBPathsArr, _fBEnd })
                {
                    var arr = f != null ? f.GetValue(builder) as Array : null;
                    if (arr != null) foreach (var p in arr) addPath(p);
                }
            }
            catch { }
            return list;
        }

        // ---- spawn de mobs: ferido nao despawn -------------------------------
        static int EnemyCurrentHp(object genEnemy)
        {
            try
            {
                if (_fGenInstance == null || _charBase == null || _mCbHealth == null) return -1;
                var inst = _fGenInstance.GetValue(genEnemy) as GameObject;
                if (inst == null) return -1;
                var cb = inst.GetComponent(_charBase);
                if (cb == null) return -1;
                return (int)_mCbHealth.Invoke(cb, null);
            }
            catch { return -1; }
        }

        public static void RecordEnemyFullHp(object genEnemy)
        {
            Cache();
            var comp = genEnemy as Component;
            if (comp == null) return;
            int hp = EnemyCurrentHp(genEnemy);
            if (hp > 0)
            {
                if (_enemyFullHp.Count > 500) _enemyFullHp.Clear();
                _enemyFullHp[comp.GetInstanceID()] = hp;
            }
        }

        // true = roda o Clear() vanilla; false = pula (mantem o inimigo ferido
        // vivo no mundo em vez de destrui-lo e renascer cheio depois).
        public static bool ShouldKeepDamagedEnemy(object genEnemy)
        {
            Cache();
            var comp = genEnemy as Component;
            if (comp == null) return true;
            int id = comp.GetInstanceID();
            int full;
            if (!_enemyFullHp.TryGetValue(id, out full)) return true;
            int hp = EnemyCurrentHp(genEnemy);
            if (hp > 0 && hp < full)
            {
                if (_enemySkipLogged.Add(id))
                    MeowgicTowerPlugin.Log.LogInfo("[Torre] mob ferido mantido no mundo (sem despawn/reset ao recuar).");
                return false;
            }
            _enemyFullHp.Remove(id);
            _enemySkipLogged.Remove(id);
            return true;
        }

        // ---- recompensa por andar ------------------------------------------
        public static void ScaleReward(int lootActivatorId)
        {
            Cache();
            if (_syncType == null || _lootType == null || _fRewardGold == null) return;
            object sync = null;
            try { sync = _mSyncFind != null ? _mSyncFind.Invoke(null, new object[] { lootActivatorId }) : null; } catch { }
            var comp = sync as Component;
            if (comp == null) return;
            Component act = null;
            try { act = comp.GetComponent(_lootType); } catch { }
            if (act == null) return;

            int aid = act.GetInstanceID();
            int origGold;
            if (!_rewardOriginals.TryGetValue(aid, out origGold))
            {
                origGold = GetInt(_fRewardGold, act);
                _rewardOriginals[aid] = origGold;
            }
            float mult = 1f;
            if (RunActive) mult = Mathf.Min(1f + (Floor - 1) * MeowgicTowerPlugin.GoldPerFloor.Value, 20f);
            int scaled = Mathf.RoundToInt(origGold * mult);
            SetField(_fRewardGold, act, scaled);
            if (mult > 1f)
                MeowgicTowerPlugin.Log.LogInfo("[Torre] recompensa do andar " + Floor + ": ouro " + origGold + " -> " + scaled + " (x" + mult.ToString("0.00") + ").");
        }

        // ---- loja de buffs temporarios --------------------------------------
        // Efeitos aplicados nos campos reais do ControllerPlayerCharacter:
        //   vida:       SetHealth(hp+50) com teto defaultHealth+50 (AddHealth
        //               trava em 100; SetHealth->_SetHealth nao), revertendo
        //               o excesso ao expirar.
        //   dano:       Fireball.damage das fireballs[] do jogador x1,5
        //               (so dano > 0; cura -5 intocada), restaurado ao expirar.
        //   projeteis:  Fireball.count +2 (loop de cast do jogo em
        //               ControllerPlayerCharacter usa count), restaurado.
        //   mana:       maxMagicStamina x2, staminaRecover x3,
        //               sprintStaminaRecover x2 + enche a barra; restaurado.
        //   velocidade: walkSpeed/sprintSpeed/sprintSpeedJump x1,3; restaurado.
        // Preco em ouro via caminho oficial GameLogic.GetMoney()/AddMoney(-n)
        // (o _AddMoneyServer com valor negativo so mexe no saldo, nao no
        // MoneyCollected). Duracoes 60-120s; recomprar renova.
        public class BuffDef
        {
            public string Id, Name, Desc;
            public int BasePrice, Duration;
            public BuffDef(string id, string name, string desc, int price, int dur)
            { Id = id; Name = name; Desc = desc; BasePrice = price; Duration = dur; }
        }

        class ActiveBuff { public BuffDef Def; public float Remaining; }

        public static readonly BuffDef[] BuffDefs = new BuffDef[]
        {
            new BuffDef("vida",       "Elixir de Vida",    "+50 de vida maxima temporaria (cura imediata ate o novo teto)", 150, 120),
            new BuffDef("dano",       "Furia Arcana",      "+50% de dano em todas as suas magias de ataque", 200, 90),
            new BuffDef("projeteis",  "Leque de Projeteis", "+2 projeteis em cada magia conjurada", 250, 60),
            new BuffDef("mana",       "Cajado Interior",   "Mana x2 (maxMagicStamina) e regeneracao x3, barra cheia", 120, 90),
            new BuffDef("velocidade", "Botas do Vento",    "+30% de velocidade de caminhada e corrida", 100, 120),
        };

        static readonly Dictionary<string, ActiveBuff> _buffs = new Dictionary<string, ActiveBuff>();
        static bool _origCaptured;
        static float _origWalk, _origSprint, _origSprintJump, _origStamRec, _origSprintRec, _origMaxMagic;
        static int _origMaxHp = 100;
        static readonly Dictionary<int, int> _origDamage = new Dictionary<int, int>();
        static readonly Dictionary<int, int> _origCount = new Dictionary<int, int>();

        public static bool ShopAvailableNow()
        {
            try
            {
                if (MeowgicTowerPlugin.ShopEnabled == null || !MeowgicTowerPlugin.ShopEnabled.Value) return false;
                int every = MeowgicTowerPlugin.ShopEveryFloors != null ? Mathf.Max(1, MeowgicTowerPlugin.ShopEveryFloors.Value) : 10;
                return RunActive && Floor > 0 && Floor % every == 0;
            }
            catch { return false; }
        }

        public static int ReadMoney()
        {
            try { return _mGetMoney != null ? (int)_mGetMoney.Invoke(null, null) : 0; }
            catch { return 0; }
        }

        static bool SpendMoney(int amount)
        {
            try { _mAddMoney?.Invoke(null, new object[] { -amount }); return true; }
            catch { return false; }
        }

        public static int PriceFor(BuffDef def)
        {
            int every = 10;
            float scale = 0.5f, mult = 1f;
            try
            {
                if (MeowgicTowerPlugin.ShopEveryFloors != null) every = Mathf.Max(1, MeowgicTowerPlugin.ShopEveryFloors.Value);
                if (MeowgicTowerPlugin.ShopPriceScale != null) scale = MeowgicTowerPlugin.ShopPriceScale.Value;
                if (MeowgicTowerPlugin.PriceMultiplier != null) mult = MeowgicTowerPlugin.PriceMultiplier.Value;
            }
            catch { }
            int tier = Mathf.Max(0, Floor / every - 1);
            return Mathf.Max(1, Mathf.RoundToInt(def.BasePrice * (1f + tier * scale) * mult));
        }

        public static float BuffRemaining(string id)
        {
            ActiveBuff ab;
            return _buffs.TryGetValue(id, out ab) ? ab.Remaining : 0f;
        }

        public static List<string> ActiveBuffLines()
        {
            var lines = new List<string>();
            foreach (var ab in _buffs.Values)
                lines.Add(ab.Def.Name + " — " + Mathf.CeilToInt(ab.Remaining) + "s");
            return lines;
        }

        static void CaptureOriginals()
        {
            if (_origCaptured || _localPlayer == null) return;
            _origWalk = GetFloat(_fWalkSpeed, _localPlayer);
            _origSprint = GetFloat(_fSprintSpeed, _localPlayer);
            _origSprintJump = GetFloat(_fSprintSpeedJump, _localPlayer);
            _origStamRec = GetFloat(_fStaminaRecover, _localPlayer);
            if (_origStamRec <= 0f) _origStamRec = 1f;
            _origSprintRec = GetFloat(_fSprintStaminaRecover, _localPlayer);
            if (_origSprintRec <= 0f) _origSprintRec = 0.3f;
            _origMaxMagic = GetFloat(_fMaxMagicStamina, _localPlayer);
            if (_origMaxMagic <= 0f) _origMaxMagic = 80f; // MAXSTAMINA do jogo
            int mh = GetInt(_fDefaultHealth, _localPlayer);
            _origMaxHp = mh > 0 ? mh : 100;
            _origDamage.Clear();
            _origCount.Clear();
            _origCaptured = true;
        }

        static Array PlayerFireballs()
        {
            try { return _fFireballs != null ? _fFireballs.GetValue(_localPlayer) as Array : null; }
            catch { return null; }
        }

        static int FbInt(object fb, string field, int fallback)
        {
            try
            {
                var f = fb.GetType().GetField(field);
                if (f != null) return (int)f.GetValue(fb);
            }
            catch { }
            return fallback;
        }

        static void SetFbInt(object fb, string field, int value)
        {
            try
            {
                var f = fb.GetType().GetField(field);
                if (f != null) f.SetValue(fb, value);
            }
            catch { }
        }

        static void SetFloat(FieldInfo f, object inst, float value)
        {
            try { f?.SetValue(inst, value); } catch { }
        }

        static void ApplyBuff(BuffDef def)
        {
            if (_localPlayer == null) return;
            CaptureOriginals();
            ActiveBuff ab;
            if (!_buffs.TryGetValue(def.Id, out ab))
            {
                ab = new ActiveBuff { Def = def };
                _buffs[def.Id] = ab;
            }
            ab.Remaining = def.Duration;
            switch (def.Id)
            {
                case "vida":
                {
                    int hp = ReadHp(_localPlayer);
                    int cap = _origMaxHp + 50;
                    int nh = Mathf.Min(cap, hp + 50);
                    if (nh != hp)
                    {
                        try { _mSetHealth?.Invoke(_localPlayer, new object[] { nh }); } catch { }
                    }
                    break;
                }
                case "dano":
                {
                    var arr = PlayerFireballs();
                    if (arr != null) foreach (var fb in arr)
                    {
                        if (fb == null) continue;
                        int key = ((Component)fb).GetInstanceID();
                        int orig;
                        if (!_origDamage.TryGetValue(key, out orig)) { orig = FbInt(fb, "damage", 0); _origDamage[key] = orig; }
                        if (orig > 0) SetFbInt(fb, "damage", Mathf.RoundToInt(orig * 1.5f));
                    }
                    break;
                }
                case "projeteis":
                {
                    var arr = PlayerFireballs();
                    if (arr != null) foreach (var fb in arr)
                    {
                        if (fb == null) continue;
                        int key = ((Component)fb).GetInstanceID();
                        int orig;
                        if (!_origCount.TryGetValue(key, out orig)) { orig = FbInt(fb, "count", 1); _origCount[key] = orig; }
                        SetFbInt(fb, "count", orig + 2);
                    }
                    break;
                }
                case "mana":
                {
                    SetFloat(_fMaxMagicStamina, _localPlayer, _origMaxMagic * 2f);
                    SetFloat(_fStaminaRecover, _localPlayer, _origStamRec * 3f);
                    SetFloat(_fSprintStaminaRecover, _localPlayer, _origSprintRec * 2f);
                    SetFloat(_fStamina, _localPlayer, _origMaxMagic * 2f);
                    break;
                }
                case "velocidade":
                {
                    SetFloat(_fWalkSpeed, _localPlayer, _origWalk * 1.3f);
                    SetFloat(_fSprintSpeed, _localPlayer, _origSprint * 1.3f);
                    SetFloat(_fSprintSpeedJump, _localPlayer, _origSprintJump * 1.3f);
                    break;
                }
            }
            ShowToast(def.Name + " ativo por " + def.Duration + "s!", 4f);
            MeowgicTowerPlugin.Log.LogInfo("[Torre] BUFF comprado: " + def.Name + " (" + def.Duration + "s).");
        }

        static void RevertBuff(BuffDef def)
        {
            if (_localPlayer == null) return;
            switch (def.Id)
            {
                case "vida":
                {
                    int hp = ReadHp(_localPlayer);
                    if (hp > _origMaxHp)
                    {
                        try { _mSetHealth?.Invoke(_localPlayer, new object[] { _origMaxHp }); } catch { }
                    }
                    break;
                }
                case "dano":
                {
                    var arr = PlayerFireballs();
                    if (arr != null) foreach (var fb in arr)
                    {
                        if (fb == null) continue;
                        int orig;
                        if (_origDamage.TryGetValue(((Component)fb).GetInstanceID(), out orig)) SetFbInt(fb, "damage", orig);
                    }
                    break;
                }
                case "projeteis":
                {
                    var arr = PlayerFireballs();
                    if (arr != null) foreach (var fb in arr)
                    {
                        if (fb == null) continue;
                        int orig;
                        if (_origCount.TryGetValue(((Component)fb).GetInstanceID(), out orig)) SetFbInt(fb, "count", orig);
                    }
                    break;
                }
                case "mana":
                {
                    SetFloat(_fMaxMagicStamina, _localPlayer, _origMaxMagic);
                    SetFloat(_fStaminaRecover, _localPlayer, _origStamRec);
                    SetFloat(_fSprintStaminaRecover, _localPlayer, _origSprintRec);
                    float st = GetFloat(_fStamina, _localPlayer);
                    if (st > _origMaxMagic) SetFloat(_fStamina, _localPlayer, _origMaxMagic);
                    break;
                }
                case "velocidade":
                {
                    SetFloat(_fWalkSpeed, _localPlayer, _origWalk);
                    SetFloat(_fSprintSpeed, _localPlayer, _origSprint);
                    SetFloat(_fSprintSpeedJump, _localPlayer, _origSprintJump);
                    break;
                }
            }
        }

        static void ClearAllBuffs(bool revert)
        {
            if (_buffs.Count == 0) { _origCaptured = false; return; }
            if (revert)
            {
                foreach (var ab in _buffs.Values) RevertBuff(ab.Def);
                MeowgicTowerPlugin.Log.LogInfo("[Torre] buffs encerrados e revertidos (" + _buffs.Count + ").");
            }
            _buffs.Clear();
            _origCaptured = false;
        }

        static void TickBuffs(float dt)
        {
            if (_buffs.Count == 0 || dt <= 0f) return;
            var expired = new List<BuffDef>();
            foreach (var ab in _buffs.Values)
            {
                ab.Remaining -= dt;
                if (ab.Remaining <= 0f) expired.Add(ab.Def);
            }
            foreach (var def in expired)
            {
                _buffs.Remove(def.Id);
                RevertBuff(def);
                ShowToast(def.Name + " expirou.", 3f);
                MeowgicTowerPlugin.Log.LogInfo("[Torre] buff expirado: " + def.Name + ".");
            }
        }

        public static void TryBuy(string buffId)
        {
            BuffDef def = null;
            foreach (var d in BuffDefs) if (d.Id == buffId) def = d;
            if (def == null || _localPlayer == null) return;
            int price = PriceFor(def);
            int money = ReadMoney();
            if (money < price)
            {
                ShowToast("Ouro insuficiente: " + def.Name + " custa " + price + " (voce tem " + money + ").", 4f);
                return;
            }
            if (!SpendMoney(price))
            {
                ShowToast("Falha ao pagar (AddMoney nao respondeu).", 4f);
                return;
            }
            ApplyBuff(def);
            MeowgicTowerPlugin.Log.LogInfo("[Torre] compra: " + def.Name + " por " + price + " de ouro (saldo era " + money + ").");
        }

        // ---- GUI helpers ------------------------------------------------------
        public static void ToggleRow(string label, ConfigEntry<bool> entry)
        {
            bool v = GUILayout.Toggle(entry.Value, " " + label);
            if (v != entry.Value) { entry.Value = v; ConfigDirty = true; }
        }
        public static void SliderRow(string label, ConfigEntry<float> entry, float min, float max)
        {
            GUILayout.Label(label + ": " + entry.Value.ToString("0.00"));
            float v = GUILayout.HorizontalSlider(entry.Value, min, max, GUILayout.Height(24));
            if (Math.Abs(v - entry.Value) > 0.001f) { entry.Value = v; ConfigDirty = true; }
        }
        public static void IntSliderRow(string label, ConfigEntry<int> entry, int min, int max)
        {
            GUILayout.Label(label + ": " + entry.Value);
            float v = GUILayout.HorizontalSlider(entry.Value, min, max, GUILayout.Height(24));
            int iv = Mathf.RoundToInt(v);
            if (iv != entry.Value) { entry.Value = iv; ConfigDirty = true; }
        }
    }
}
