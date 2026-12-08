// Meowgic Meoultimate Edition 1.03 (ex-Meowstick Meoultimate) - mod BepInEx (Unity Mono)
// para o Meowgic (Steam AppID 4252290). Historico completo em CHANGELOG.md.
//
// Objetivo: movimentacao totalmente via joystick de Xbox Series X|S (XInput),
// seguindo os padroes levantados na pesquisa em research/PATTERNS.md:
//   stick esquerdo analogico = mover (magnitude = velocidade, igual a
//     jogos 3a pessoa com suporte total a controle na Steam)
//   stick direito = camera/mira
//   A (buttonSouth) = pular, L3/borda = correr, X = interagir, Y/RB = usar,
//   B = soltar item, LB = ponteiro,
//   R3 (click do stick direito) = trocar camera 1a/3a pessoa (KeyView),
//   Share = empurrar-para-falar (push-to-talk / voz), Start/Menu = Esc (pausa).
//   Ao conectar o controle, um HUD (cant. inferior esquerdo) desenha as
//   figuras dos botoes do Xbox com a acao de cada um (F11 liga/desliga).
//
// Como o Meowgic le entrada (reverse engineering de Assembly-CSharp.dll):
//   ControllerPlayerCharacter.UpdateAxis() -> le WASD via RemapKeyboardKey
//     ("KeyMoveForward" etc.) com Input.GetKey e sobrescreve MovementAxis
//     com Input.GetAxis("Horizontal"/"Vertical") no layout padrao. Os eixos
//     padrao do InputManager sao SO teclado (a/d, w/s): zero joystick nativo.
//   HandleMovementInput() consome GetAxis("Horizontal"/"Vertical") (=MovementAxis)
//   HandleMouseLook() consome GetAxis("Mouse X"/"Mouse Y") x lookSpeedX/Y
//   get_ShouldJump() -> Input.GetKeyDown(Remap("KeyJump")) + IsGrounded/coyote
//   get_IsSprintingKey() -> Input.GetKey(Remap("KeySprint")) ou PlayerPref HoldSprint
//
// Estrategia do mod (Harmony, sem tocar nos DLLs do jogo):
//   1) Postfix em UpdateAxis: sobrescreve Target/Active/MovementAxis com o
//      vetor do stick esquerdo (+ D-pad digital), deadzone radial.
//   2) Postfix em GetAxis("Mouse X/Y"): soma/substitui pela delta do stick direito.
//   3) Postfix em get_ShouldJump / get_IsSprintingKey: botoes do Xbox.
//   4) Postfix generico em Input.GetKey/GetKeyDown: mapeia botoes do Xbox
//      para as KeyCodes remapeaveis (KeyInteract, KeyUse, KeyDrop, ...),
//      lidas via RemapKeyboardKey.Key() do proprio jogo (respeita remapeamento).
// Leitura do controle: Unity.InputSystem.Gamepad (XInput no Windows/Proton
// aceita Xbox One/Series/Elite). Fallback de botoes via KeyCode.JoystickButton*
// quando o InputSystem nao enxerga o aparelho.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MeowgicXboxJoystick
{
    [BepInPlugin(PluginGuid, "Meowgic Meoultimate Edition", PluginVersion)]
    public class MeowgicXboxJoystickPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.xboxjoystick";
        public const string PluginVersion = "1.06";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<bool> CfgJoystickOnlyMovement;
        internal static ConfigEntry<bool> CfgJoystickOnlyLook;
        internal static ConfigEntry<float> CfgDeadzone;
        internal static ConfigEntry<float> CfgLookDeadzone;
        internal static ConfigEntry<float> CfgLookSensitivity;
        internal static ConfigEntry<bool> CfgInvertY;
        internal static ConfigEntry<int> CfgSprintMode; // 0=L3, 1=borda do stick, 2=ambos
        internal static ConfigEntry<float> CfgSprintEdge;
        internal static ConfigEntry<bool> CfgExtraActions;
        internal static ConfigEntry<bool> CfgRumbleOnJump;
        internal static ConfigEntry<bool> CfgCameraToggleR3;
        internal static ConfigEntry<bool> CfgMenuButtonEsc;
        internal static ConfigEntry<bool> CfgShowPrompts;
        internal static ConfigEntry<bool> CfgPromptsStayVisible;
        internal static ConfigEntry<float> CfgPromptSeconds;
        internal static ConfigEntry<KeyboardShortcut> CfgTogglePromptsKey;
        internal static ConfigEntry<bool> CfgMenuCursor;
        internal static ConfigEntry<float> CfgMenuCursorSpeed;
        internal static ConfigEntry<bool> CfgControlsIcons;

        void Awake()
        {
            Log = Logger;
            CfgEnabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o mod inteiro.");
            CfgJoystickOnlyMovement = Config.Bind("Movimento", "JoystickOnlyMovement", true,
                "true = WASD/teclado ignorado no UpdateAxis, so o stick esquerdo (+D-pad) move. false = mistura teclado+stick (vale o maior).");
            CfgDeadzone = Config.Bind("Movimento", "LeftStickDeadzone", 0.18f,
                "Deadzone radial do stick esquerdo (0 a 0.9). Padrao de mercado em jogos Steam de 3a pessoa: 0.125-0.20.");
            CfgSprintMode = Config.Bind("Movimento", "SprintMode", 2,
                "0=so L3 (click do stick esquerdo), 1=so empurrar o stick ate a borda, 2=ambos.");
            CfgSprintEdge = Config.Bind("Movimento", "SprintEdgeThreshold", 0.93f,
                "Magnitude do stick esquerdo a partir da qual considera-se correr (quando SprintMode usa a borda).");
            CfgJoystickOnlyLook = Config.Bind("Camera", "JoystickOnlyLook", true,
                "true = mouse ignorado na mira, so o stick direito observa. false = soma mouse+stick.");
            CfgLookDeadzone = Config.Bind("Camera", "RightStickDeadzone", 0.20f, "Deadzone radial do stick direito.");
            CfgLookSensitivity = Config.Bind("Camera", "LookSensitivity", 3.0f,
                "Sensibilidade da camera. Valor retornado como se fosse 'Mouse X/Y' por frame a 60 FPS, multiplicado por lookSpeedX/Y do jogo. Aumente/diminua ao seu gosto.");
            CfgInvertY = Config.Bind("Camera", "InvertY", false, "Inverte o eixo vertical da camera (stick direito).");
            CfgExtraActions = Config.Bind("Botoes", "ExtraActionMapping", true,
                "Mapeia X=interagir, Y/RB=usar, B=soltar, R3=trocar camera (KeyView), LB=ponteiro, Share=push-to-talk, via Input.GetKey/GetKeyDown.");
            CfgRumbleOnJump = Config.Bind("Botoes", "RumbleOnJump", false,
                "Vibracao curta do controle ao pular (assistant via Gamepad.SetMotorSpeeds; pode nao funcionar sob Proton).");
            CfgCameraToggleR3 = Config.Bind("Botoes", "CameraToggleOnR3", true,
                "true = clique do stick direito (R3) troca a camera 1a/3a pessoa (KeyView) - padrao Xbox. false = volta ao RB antigo (conflita com Usar).");
            CfgMenuButtonEsc = Config.Bind("Botoes", "MenuButtonAsEscape", true,
                "Botao Start/Menu do Xbox funciona como Escape (pausa/abrir menus e soltar o cursor).");
            CfgShowPrompts = Config.Bind("Interface", "ShowButtonPrompts", true,
                "Mostra as figuras dos botoes do Xbox (HUD) quando o joystick esta conectado.");
            CfgPromptsStayVisible = Config.Bind("Interface", "PromptsStayVisible", true,
                "true = o painel de botoes fica visivel enquanto o controle estiver conectado. false = so aparece por PromptSeconds apos conectar.");
            CfgPromptSeconds = Config.Bind("Interface", "PromptSecondsAfterConnect", 12f,
                "Quantos segundos o painel de botoes fica visivel apos conectar (quando PromptsStayVisible=false).");
            CfgTogglePromptsKey = Config.Bind("Interface", "TogglePromptsKey", new KeyboardShortcut(KeyCode.F11),
                "Tecla que liga/desliga o painel de figuras dos botoes na hora.");
            CfgMenuCursor = Config.Bind("Interface", "MenuCursorWithJoystick", true,
                "Nos menus (cursor do jogo visivel ou pausa), o stick direito move o cursor do mouse (user32 via Proton/Wine), A/RT clica e o D-pad rola a tela.");
            CfgMenuCursorSpeed = Config.Bind("Interface", "MenuCursorSpeedPixelsPerSecond", 850f,
                "Velocidade do cursor de menu com o joystick (pixels/segundo na borda do stick).");
            CfgControlsIcons = Config.Bind("Interface", "ShowXboxIconsInGameControls", true,
                "Com o controle conectado, desenha os icones Xbox sobre os rotulos de tecla da tela de controles do jogo (Settings), mapeados para o botao real de cada acao.");

            // HUD das figuras dos botoes num objeto DontDestroyOnLoad: assim o
            // Update/OnGUI dele sobrevive a troca de cena (o Update do plugin
            // BepInEx para de rodar apos a troca de cena neste jogo).
            try
            {
                var go = new GameObject("MeowgicXboxPromptHud");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<PromptHudBehaviour>();
            }
            catch (Exception ex) { Log.LogWarning("[XboxJoystick] HUD de botoes falhou: " + ex.Message); }

            var harmony = new Harmony(PluginGuid);
            try
            {
                PatchControllerPlayerCharacter(harmony);
                PatchLegacyInput(harmony);
                Log.LogInfo("[XboxJoystick] patches aplicados (UpdateAxis, GetAxis, ShouldJump, IsSprintingKey, Input.GetKey*).");
            }
            catch (Exception ex)
            {
                Log.LogError("[XboxJoystick] falha ao aplicar patches: " + ex);
            }
            Log.LogInfo("[XboxJoystick] carregado. Mapeamento: stick esq=mover, stick dir=camera, R3=trocar camera, A=pular, L3/borda=correr, X=interagir, Y/RB=usar, B=soltar, LB=ponteiro, Share=push-to-talk, Start=Esc. Figuras dos botoes: HUD ao conectar (F11 alterna). Menus: stick direito = cursor, A/RT = clique; menu principal: D-pad/stick seleciona, A confirma.");
        }

        static Type FindGameType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); } catch { continue; }
                foreach (var t in types)
                    if (t.Name == name && t.Namespace == null) return t;
                    else if (t.FullName == name) return t;
            }
            return null;
        }

        void PatchControllerPlayerCharacter(Harmony harmony)
        {
            var t = FindGameType("ControllerPlayerCharacter");
            if (t == null) throw new Exception("Tipo ControllerPlayerCharacter nao encontrado em Assembly-CSharp.");
            Joy.Cache(t);

            var updateAxis = AccessTools.Method(t, "UpdateAxis");
            if (updateAxis != null)
                harmony.Patch(updateAxis, postfix: new HarmonyMethod(typeof(JoyPatches), nameof(JoyPatches.UpdateAxisPostfix)));

            var getAxis = AccessTools.Method(t, "GetAxis");
            if (getAxis != null)
                harmony.Patch(getAxis, postfix: new HarmonyMethod(typeof(JoyPatches), nameof(JoyPatches.GetAxisPostfix)));

            var shouldJump = AccessTools.PropertyGetter(t, "ShouldJump");
            if (shouldJump == null) shouldJump = AccessTools.Method(t, "get_ShouldJump");
            if (shouldJump != null)
                harmony.Patch(shouldJump, postfix: new HarmonyMethod(typeof(JoyPatches), nameof(JoyPatches.ShouldJumpPostfix)));

            var sprintKey = AccessTools.PropertyGetter(t, "IsSprintingKey");
            if (sprintKey == null) sprintKey = AccessTools.Method(t, "get_IsSprintingKey");
            if (sprintKey != null)
                harmony.Patch(sprintKey, postfix: new HarmonyMethod(typeof(JoyPatches), nameof(JoyPatches.SprintingKeyPostfix)));
        }

        void PatchLegacyInput(Harmony harmony)
        {
            // UnityEngine.Input (legacy) - GetKey/GetKeyDown(KeyCode)
            var inputType = typeof(UnityEngine.Input);
            var getKey = AccessTools.Method(inputType, "GetKey", new[] { typeof(KeyCode) });
            var getKeyDown = AccessTools.Method(inputType, "GetKeyDown", new[] { typeof(KeyCode) });
            if (getKey != null)
                harmony.Patch(getKey, postfix: new HarmonyMethod(typeof(JoyPatches), nameof(JoyPatches.GetKeyPostfix)));
            if (getKeyDown != null)
                harmony.Patch(getKeyDown, postfix: new HarmonyMethod(typeof(JoyPatches), nameof(JoyPatches.GetKeyDownPostfix)));
        }

        float _nextPadLog;
        void Update()
        {
            if (!CfgEnabled.Value) return;
            var gp = Joy.Gamepad;
            if (gp != null && Time.time > _nextPadLog)
            {
                _nextPadLog = Time.time + 10f;
                // Log fica em Joy (primeira deteccao). Aqui so rumble de expiracao:
            }
            if (Joy.RumbleUntil > 0f && Time.time >= Joy.RumbleUntil)
            {
                Joy.RumbleUntil = 0f;
                try { gp?.SetMotorSpeeds(0f, 0f); } catch { }
            }
            // menu principal (titulo): o Update do plugin roda na cena inicial,
            // entao o cursor/navegacao de menu tambem e tickado daqui (guarda de
            // frame dentro de TickMenuCursor evita tick duplo com o HUD).
            try { PromptHudBehaviour.TickMenuCursor(); } catch { }
        }
    }

    internal static class Joy
    {
        static Type _playerType;
        static FieldInfo _fMovement, _fActive, _fTarget;
        static FieldInfo _fCoyote, _fMovingPlatform;
        static MethodInfo _mIsGrounded;
        static bool _wasConnected;
        public static float LastConnectTime = -999f;
        public static string DeviceName = "";

        public static float RumbleUntil;

        public static void Cache(Type playerType)
        {
            _playerType = playerType;
            _fMovement = AccessTools.Field(playerType, "MovementAxis");
            _fActive = AccessTools.Field(playerType, "ActiveMovementAxis");
            _fTarget = AccessTools.Field(playerType, "TargetMovementAxis");
            _fCoyote = AccessTools.Field(playerType, "coyoteTime");
            _fMovingPlatform = AccessTools.Field(playerType, "movingPlatform");
            _mIsGrounded = AccessTools.Method(playerType, "IsGrounded");
        }

        public static object PlayerInstanceField(FieldInfo f, object inst)
        {
            return f != null ? f.GetValue(inst) : null;
        }
        public static void SetPlayerField(FieldInfo f, object inst, Vector2 v)
        {
            if (f != null) f.SetValue(inst, v);
        }
        public static bool IsGroundedSafe(object inst)
        {
            try { return _mIsGrounded != null && (bool)_mIsGrounded.Invoke(inst, null); }
            catch { return false; }
        }

        // Mesma condicao do get_ShouldJump do jogo: grounded OU plataforma
        // movel sob os pes OU dentro da janela de coyote (coyoteTime > 0).
        // (A v1.0 so olhava IsGrounded e perdia pulo na borda/plataforma.)
        public static bool CanJumpNow(object inst)
        {
            if (IsGroundedSafe(inst)) return true;
            try
            {
                if (_fMovingPlatform != null && (int)_fMovingPlatform.GetValue(inst) != 0) return true;
                if (_fCoyote != null && (float)_fCoyote.GetValue(inst) > 0f) return true;
            }
            catch { }
            return false;
        }

        public static Gamepad Gamepad
        {
            get
            {
                var gp = Gamepad.current;
                if (gp == null)
                {
                    foreach (var g in Gamepad.all)
                        if (g != null) { gp = g; break; }
                }
                return gp;
            }
        }

        // Conectado = Gamepad do InputSystem OU qualquer botao legacy apertado
        // (fallback quando o Proton nao expoe o controle ao InputSystem).
        public static bool Connected
        {
            get
            {
                if (Gamepad != null) return true;
                for (int i = 0; i <= 9; i++)
                    if (LegacyButton(i, false)) return true;
                return false;
            }
        }

        // ---- menu principal do jogo (Menu.buttons + EventSystem) ----------
        static Type _menuType, _settingsType, _esType;
        static MethodInfo _mMenuActive, _mSettingsActive;
        static FieldInfo _fMenuInstance, _fMenuButtons;
        static PropertyInfo _esCurrentGet;
        static MethodInfo _esSelectedGet, _esSelectedSet;
        static bool _menuCacheTried;

        internal static Type FindTypeByFullName(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] ts;
                try { ts = asm.GetTypes(); } catch { continue; }
                foreach (var t in ts) if (t.FullName == fullName) return t;
            }
            return null;
        }

        static void EnsureMenuCache()
        {
            if (_menuCacheTried) return;
            _menuCacheTried = true;
            try
            {
                _menuType = FindTypeByFullName("Menu");
                if (_menuType != null)
                {
                    _mMenuActive = AccessTools.Method(_menuType, "Active");
                    _fMenuInstance = AccessTools.Field(_menuType, "instance");
                    _fMenuButtons = AccessTools.Field(_menuType, "buttons");
                }
                _settingsType = FindTypeByFullName("Settings");
                if (_settingsType != null) _mSettingsActive = AccessTools.Method(_settingsType, "Active");
                _esType = FindTypeByFullName("UnityEngine.EventSystems.EventSystem");
                if (_esType != null)
                {
                    _esCurrentGet = _esType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                    var inst = _esType.GetProperties(BindingFlags.Public | BindingFlags.Instance);
                    foreach (var p in inst)
                    {
                        if (p.Name == "currentSelectedGameObject") { _esSelectedGet = p.GetGetMethod(); _esSelectedSet = p.GetSetMethod(); }
                    }
                }
            }
            catch { }
        }

        public static bool GameMenuActive()
        {
            EnsureMenuCache();
            try { return _mMenuActive != null && (bool)_mMenuActive.Invoke(null, null); }
            catch { return false; }
        }

        public static bool SettingsMenuActive()
        {
            EnsureMenuCache();
            try { return _mSettingsActive != null && (bool)_mSettingsActive.Invoke(null, null); }
            catch { return false; }
        }

        public static object[] MainMenuButtons()
        {
            EnsureMenuCache();
            try
            {
                if (_fMenuInstance == null || _fMenuButtons == null) return null;
                object inst = _fMenuInstance.GetValue(null);
                if (inst == null) return null;
                var arr = _fMenuButtons.GetValue(inst) as Array;
                if (arr == null) return null;
                var list = new List<object>();
                foreach (var o in arr) if (o != null) list.Add(o);
                return list.ToArray();
            }
            catch { return null; }
        }

        public static void SetUiSelected(GameObject go)
        {
            EnsureMenuCache();
            try
            {
                if (_esCurrentGet == null || _esSelectedSet == null) return;
                object es = _esCurrentGet.GetValue(null, null);
                if (es != null) _esSelectedSet.Invoke(es, new object[] { go });
            }
            catch { }
        }

        public static void InvokeButtonClick(object button)
        {
            try
            {
                if (button == null) return;
                var prop = button.GetType().GetProperty("onClick", BindingFlags.Public | BindingFlags.Instance);
                object evt = prop != null ? prop.GetValue(button, null) : null;
                if (evt == null) return;
                var inv = evt.GetType().GetMethod("Invoke", Type.EmptyTypes);
                inv?.Invoke(evt, null);
            }
            catch { }
        }

        // Chamado todo frame pelo HUD: loga UMA vez a cada conexao (a v1.0
        // logava a cada 10s para sempre) e marca o instante p/ o painel de
        // figuras dos botoes aparecer.
        public static void PollConnection()
        {
            bool c = false;
            try { c = Connected; } catch { }
            if (c && !_wasConnected)
            {
                LastConnectTime = Time.time;
                try
                {
                    var gp = Gamepad;
                    DeviceName = gp != null ? (gp.displayName ?? "") : "";
                    if (string.IsNullOrEmpty(DeviceName) && gp != null && gp.device != null)
                        DeviceName = gp.device.description.deviceClass.ToString();
                    if (string.IsNullOrEmpty(DeviceName)) DeviceName = "controle (fallback legacy)";
                }
                catch { DeviceName = "controle"; }
                try { PromptHudBehaviour.ResetForcedHidden(); } catch { }
                try { MeowgicXboxJoystickPlugin.Log.LogInfo("[XboxJoystick] joystick conectado: " + DeviceName + " - figuras dos botoes no canto inferior esquerdo (F11 alterna)."); } catch { }
            }
            _wasConnected = c;
        }

        // Fallback de botoes via legacy (layout Xbox no Unity: 0=A,1=B,2=X,3=Y,4=LB,5=RB,6=View,7=Menu,8=L3,9=R3)
        // Guarda de reentrancia: GetKey/GetKeyDown sao patcheados abaixo; sem ela,
        // o fallback chamaria o postfix de novo (recursao) quando o InputSystem
        // nao tem o controle (button==null) mas um gamepad existe.
        static bool _inLegacyButton;
        static bool LegacyButton(int idx, bool down)
        {
            if (_inLegacyButton) return false;
            _inLegacyButton = true;
            try
            {
                var kc = (KeyCode)((int)KeyCode.JoystickButton0 + idx);
                return down ? UnityEngine.Input.GetKeyDown(kc) : UnityEngine.Input.GetKey(kc);
            }
            finally { _inLegacyButton = false; }
        }

        public static bool Button(ButtonControl c, bool down, int legacyIdx)
        {
            if (c != null) return down ? c.wasPressedThisFrame : c.isPressed;
            return LegacyButton(legacyIdx, down);
        }

        public static bool SouthDown() { var gp = Gamepad; return Button(gp?.buttonSouth, true, 0); }
        public static bool SouthHeld() { var gp = Gamepad; return Button(gp?.buttonSouth, false, 0); }
        public static bool EastDown() { var gp = Gamepad; return Button(gp?.buttonEast, true, 1); }
        public static bool EastHeld() { var gp = Gamepad; return Button(gp?.buttonEast, false, 1); }
        public static bool WestDown() { var gp = Gamepad; return Button(gp?.buttonWest, true, 2); }
        public static bool WestHeld() { var gp = Gamepad; return Button(gp?.buttonWest, false, 2); }
        public static bool NorthDown() { var gp = Gamepad; return Button(gp?.buttonNorth, true, 3); }
        public static bool NorthHeld() { var gp = Gamepad; return Button(gp?.buttonNorth, false, 3); }
        public static bool LeftShoulderDown() { var gp = Gamepad; return Button(gp?.leftShoulder, true, 4); }
        public static bool LeftShoulderHeld() { var gp = Gamepad; return Button(gp?.leftShoulder, false, 4); }
        public static bool RightShoulderDown() { var gp = Gamepad; return Button(gp?.rightShoulder, true, 5); }
        public static bool RightShoulderHeld() { var gp = Gamepad; return Button(gp?.rightShoulder, false, 5); }
        public static bool ShareDown() { var gp = Gamepad; return Button(gp?.selectButton, true, 6); }
        public static bool ShareHeld() { var gp = Gamepad; return Button(gp?.selectButton, false, 6); }
        public static bool MenuDown() { var gp = Gamepad; return Button(gp?.startButton, true, 7); }
        public static bool MenuHeld() { var gp = Gamepad; return Button(gp?.startButton, false, 7); }
        public static bool RightStickClickDown() { var gp = Gamepad; return Button(gp?.rightStickButton, true, 9); }
        public static bool RightStickClickHeld() { var gp = Gamepad; return Button(gp?.rightStickButton, false, 9); }

        public static Vector2 RadialDeadzone(Vector2 v, float dz)
        {
            float mag = v.magnitude;
            if (mag < dz || mag < 0.0001f) return Vector2.zero;
            float scaled = Mathf.Clamp01((mag - dz) / Mathf.Max(0.0001f, 1f - dz));
            return v.normalized * scaled;
        }

        public static Vector2 LeftStick()
        {
            var gp = Gamepad;
            Vector2 v = gp != null ? gp.leftStick.ReadValue() : Vector2.zero;
            v = RadialDeadzone(v, MeowgicXboxJoystickPlugin.CfgDeadzone.Value);
            // D-pad digital (8 direcoes) soma como eixo unitario
            if (gp != null)
            {
                var d = gp.dpad;
                Vector2 dv = Vector2.zero;
                if (d.up.isPressed) dv.y += 1f;
                if (d.down.isPressed) dv.y -= 1f;
                if (d.left.isPressed) dv.x -= 1f;
                if (d.right.isPressed) dv.x += 1f;
                if (dv.sqrMagnitude > v.sqrMagnitude) v = dv;
            }
            return Vector2.ClampMagnitude(v, 1f);
        }

        public static Vector2 RightStick()
        {
            var gp = Gamepad;
            Vector2 v = gp != null ? gp.rightStick.ReadValue() : Vector2.zero;
            v = RadialDeadzone(v, MeowgicXboxJoystickPlugin.CfgLookDeadzone.Value);
            if (MeowgicXboxJoystickPlugin.CfgInvertY.Value) v.y = -v.y;
            return v;
        }

        public static bool LeftStickClick()
        {
            var gp = Gamepad;
            if (gp != null) return gp.leftStickButton.isPressed;
            return LegacyButton(8, false);
        }

        // Magnitude CRUA do stick esquerdo (sem deadzone): o limiar de correr
        // pela borda compara com o curso fisico real do stick (a v1.0 usava
        // o vetor ja reescalado pela deadzone e o limiar 0,93 quase nunca batia).
        public static float RawLeftMagnitude()
        {
            var gp = Gamepad;
            return gp != null ? gp.leftStick.ReadValue().magnitude : 0f;
        }

        public static void ApplyMoveVector(object inst, Vector2 vec)
        {
            // Mesma suavizacao do jogo: MovementAxis MoveTowards(Active, dt*10)
            float dt = Time.deltaTime;
            Vector2 curMove = (Vector2)(PlayerInstanceField(_fMovement, inst) ?? Vector2.zero);
            Vector2 smoothed = Vector2.MoveTowards(curMove, vec, dt * 10f);
            SetPlayerField(_fTarget, inst, vec);
            SetPlayerField(_fActive, inst, vec);
            SetPlayerField(_fMovement, inst, smoothed);
        }

        public static Vector2 CurrentMovement(object inst)
        {
            return (Vector2)(PlayerInstanceField(_fMovement, inst) ?? Vector2.zero);
        }
    }

    internal static class JoyPatches
    {
        // Menu aberto = cursor do jogo visivel OU jogo pausado. Nesse estado o
        // joystick NAO pode mover o gato nem girar a camera (era o que quebrava
        // a navegacao nos menus: o stick mexia o personagem junto).
        public static bool MenuOpen()
        {
            try { return Cursor.visible || Time.timeScale <= 0f; } catch { return false; }
        }

        static void AttachPromptHud(object instance)
        {
            try
            {
                var comp = instance as Component;
                if (comp != null && comp.GetComponent<PromptHudBehaviour>() == null)
                    comp.gameObject.AddComponent<PromptHudBehaviour>();
            }
            catch { }
        }

        // ---------- 1) Movimento: UpdateAxis ----------
        public static void UpdateAxisPostfix(object __instance)
        {
            if (!MeowgicXboxJoystickPlugin.CfgEnabled.Value || __instance == null) return;
            Joy.PollConnection();
            AttachPromptHud(__instance); // HUD dos botoes grudado no jogador (padrao dos outros mods)
            if (Joy.Gamepad == null) return; // sem controle: comportamento original (teclado)
            if (MenuOpen()) { Joy.ApplyMoveVector(__instance, Vector2.zero); return; }
            Vector2 vec = Joy.LeftStick();
            if (MeowgicXboxJoystickPlugin.CfgJoystickOnlyMovement.Value)
            {
                Joy.ApplyMoveVector(__instance, vec);
            }
            else
            {
                Vector2 cur = Joy.CurrentMovement(__instance);
                if (vec.sqrMagnitude > cur.sqrMagnitude)
                    Joy.ApplyMoveVector(__instance, vec);
            }
        }

        // ---------- 2) Camera: GetAxis("Mouse X"/"Mouse Y") ----------
        public static void GetAxisPostfix(object __instance, string axis, ref float __result)
        {
            if (!MeowgicXboxJoystickPlugin.CfgEnabled.Value || axis == null) return;
            if (axis != "Mouse X" && axis != "Mouse Y") return;
            var gp = Joy.Gamepad;
            if (gp == null) return;
            if (MenuOpen()) { __result = 0f; return; } // no menu o stick direito e o cursor, nao a camera
            Vector2 rs = Joy.RightStick();
            float scale = MeowgicXboxJoystickPlugin.CfgLookSensitivity.Value * Time.deltaTime * 60f;
            float stickVal = (axis == "Mouse X" ? rs.x : rs.y) * scale;
            __result = MeowgicXboxJoystickPlugin.CfgJoystickOnlyLook.Value ? stickVal : __result + stickVal;
        }

        // ---------- 3a) Pulo: get_ShouldJump ----------
        public static void ShouldJumpPostfix(object __instance, ref bool __result)
        {
            if (!MeowgicXboxJoystickPlugin.CfgEnabled.Value || __result) return;
            if (MenuOpen()) return;
            if (!Joy.SouthDown()) return;
            if (Joy.CanJumpNow(__instance))
            {
                __result = true;
                if (MeowgicXboxJoystickPlugin.CfgRumbleOnJump.Value)
                {
                    try { Joy.Gamepad?.SetMotorSpeeds(0.25f, 0.12f); Joy.RumbleUntil = Time.time + 0.09f; } catch { }
                }
            }
        }

        // ---------- 3b) Correr: get_IsSprintingKey ----------
        public static void SprintingKeyPostfix(ref bool __result)
        {
            if (!MeowgicXboxJoystickPlugin.CfgEnabled.Value || __result) return;
            if (MenuOpen()) return;
            int mode = MeowgicXboxJoystickPlugin.CfgSprintMode.Value;
            if (mode == 0 || mode == 2)
            {
                if (Joy.LeftStickClick()) { __result = true; return; }
            }
            if (mode == 1 || mode == 2)
            {
                if (Joy.RawLeftMagnitude() >= MeowgicXboxJoystickPlugin.CfgSprintEdge.Value)
                    __result = true;
            }
        }

        // ---------- 4) Botoes extras via Input.GetKey/GetKeyDown ----------
        static readonly Dictionary<string, KeyCode> _remapCache = new Dictionary<string, KeyCode>();
        static MethodInfo _remapKeyMethod;
        static float _nextRemapRefresh;
        static bool _remapTried;

        static void RefreshRemap()
        {
            if (Time.time < _nextRemapRefresh && _remapCache.Count > 0) return;
            _nextRemapRefresh = Time.time + 1.5f;
            if (!_remapTried)
            {
                _remapTried = true;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] ts;
                    try { ts = asm.GetTypes(); } catch { continue; }
                    foreach (var t in ts)
                        if (t.Name == "RemapKeyboardKey")
                        {
                            _remapKeyMethod = AccessTools.Method(t, "Key", new[] { typeof(string), typeof(KeyCode) })
                                              ?? AccessTools.Method(t, "Key");
                            break;
                        }
                    if (_remapKeyMethod != null) break;
                }
            }
            if (_remapKeyMethod == null) return;
            string[] actions = { "KeyJump", "KeyInteract", "KeyUse", "KeyDrop", "KeyView", "KeyPointer", "KeyPushToTalk", "KeySprint" };
            foreach (var a in actions)
            {
                try
                {
                    object r = _remapKeyMethod.Invoke(null, new object[] { a, KeyCode.None });
                    if (r is KeyCode kc && kc != KeyCode.None) _remapCache[a] = kc;
                }
                catch { }
            }
        }

        static bool ActionMatches(KeyCode key, string action)
        {
            KeyCode mapped;
            return _remapCache.TryGetValue(action, out mapped) && mapped == key;
        }

        static bool ViewHeld()
        {
            // Padrao: clique do stick direito (R3) troca 1a/3a pessoa; o RB da
            // v1.0 tambem disparava KeyUse ao mesmo tempo (conflito corrigido).
            return MeowgicXboxJoystickPlugin.CfgCameraToggleR3.Value
                ? Joy.RightStickClickHeld()
                : Joy.RightShoulderHeld();
        }

        static bool ViewDown()
        {
            return MeowgicXboxJoystickPlugin.CfgCameraToggleR3.Value
                ? Joy.RightStickClickDown()
                : Joy.RightShoulderDown();
        }

        static bool ExtraHeld(KeyCode key)
        {
            if (ActionMatches(key, "KeyInteract") && Joy.WestHeld()) return true;        // X = interagir
            if (ActionMatches(key, "KeyUse") && (Joy.NorthHeld() || Joy.RightShoulderHeld())) return true; // Y/RB = usar
            if (ActionMatches(key, "KeyDrop") && Joy.EastHeld()) return true;            // B = soltar
            if (ActionMatches(key, "KeyView") && ViewHeld()) return true;                // R3 = trocar camera (1a/3a pessoa)
            if (ActionMatches(key, "KeyPointer") && Joy.LeftShoulderHeld()) return true; // LB = ponteiro
            if (ActionMatches(key, "KeyPushToTalk") && Joy.ShareHeld()) return true;     // Share/View = push-to-talk
            if (ActionMatches(key, "KeySprint") && Joy.LeftStickClick()) return true;    // L3 = correr (redundante c/ patch 3b)
            return false;
        }

        static bool ExtraDown(KeyCode key)
        {
            if (ActionMatches(key, "KeyInteract") && Joy.WestDown()) return true;
            if (ActionMatches(key, "KeyUse") && (Joy.NorthDown() || Joy.RightShoulderDown())) return true;
            if (ActionMatches(key, "KeyDrop") && Joy.EastDown()) return true;
            if (ActionMatches(key, "KeyView") && ViewDown()) return true;
            if (ActionMatches(key, "KeyPointer") && Joy.LeftShoulderDown()) return true;
            if (ActionMatches(key, "KeyPushToTalk") && Joy.ShareDown()) return true;
            return false;
        }

        public static void GetKeyPostfix(KeyCode key, ref bool __result)
        {
            if (!MeowgicXboxJoystickPlugin.CfgEnabled.Value || __result) return;
            if (key == KeyCode.Escape && MeowgicXboxJoystickPlugin.CfgMenuButtonEsc.Value && Joy.MenuHeld()) { __result = true; return; }
            if (MenuOpen()) return; // botoes X/Y/B etc. nao agem no jogo com menu aberto
            if (!MeowgicXboxJoystickPlugin.CfgExtraActions.Value) return;
            if (Joy.Gamepad == null) return;
            RefreshRemap();
            if (ExtraHeld(key)) __result = true;
        }

        public static void GetKeyDownPostfix(KeyCode key, ref bool __result)
        {
            if (!MeowgicXboxJoystickPlugin.CfgEnabled.Value || __result) return;
            if (key == KeyCode.Escape && MeowgicXboxJoystickPlugin.CfgMenuButtonEsc.Value && Joy.MenuDown()) { __result = true; return; }
            if (MenuOpen()) return;
            if (!MeowgicXboxJoystickPlugin.CfgExtraActions.Value) return;
            if (Joy.Gamepad == null) return;
            RefreshRemap();
            if (ExtraDown(key)) __result = true;
        }
    }

    // ------------------------------------------------------------ HUD botoes
    // Figuras dos botoes do Xbox desenhadas em IMGUI quando o joystick
    // conecta (objeto DontDestroyOnLoad, criado no Awake do plugin).
    // Cores classicas Xbox: A verde, B vermelho, X azul, Y amarelo.
    public class PromptHudBehaviour : MonoBehaviour
    {
        static bool _forcedHidden;
        static bool _drawLogged;
        static readonly Dictionary<string, Texture2D> _circleTex = new Dictionary<string, Texture2D>();

        public static void ResetForcedHidden() { _forcedHidden = false; }

        // ---- icones Xbox na tela de controles do jogo -------------------------
        // KeyboardKeyBinding (action + text) recarrega o rotulo todo frame;
        // por isso desenhamos os glifos POR CIMA do retangulo do texto quando
        // o controle esta conectado, sem brigar com o UI.Text do jogo.
        static Type _kkbType;
        static FieldInfo _fKkbAction, _fKkbText;
        static bool _kkbTried;
        static readonly List<object> _bindings = new List<object>();
        static float _nextBindingScan;

        static void EnsureKkbCache()
        {
            if (_kkbTried) return;
            _kkbTried = true;
            try
            {
                _kkbType = Joy.FindTypeByFullName("KeyboardKeyBinding");
                if (_kkbType != null)
                {
                    _fKkbAction = AccessTools.Field(_kkbType, "action");
                    _fKkbText = AccessTools.Field(_kkbType, "text");
                }
            }
            catch { }
        }

        static void RefreshBindings()
        {
            EnsureKkbCache();
            if (_kkbType == null) return;
            if (Time.time < _nextBindingScan) return;
            _nextBindingScan = Time.time + 0.5f;
            try
            {
                _bindings.Clear();
                var all = UnityEngine.Object.FindObjectsOfType(_kkbType);
                foreach (var o in all)
                {
                    var c = o as Component;
                    if (c != null && c.gameObject.activeInHierarchy) _bindings.Add(o);
                }
            }
            catch { }
        }

        static bool ActionGlyph(string action, Rect r, out bool handled)
        {
            handled = true;
            switch (action)
            {
                case "KeyMoveForward": case "KeyMoveBack": case "KeyMoveLeft": case "KeyMoveRight":
                    StickGlyph(r, Vector2.zero, Joy.LeftStickClick()); return true;
                case "KeyJump": Glyph(r, new Color(0.30f, 0.85f, 0.30f), "A", Joy.SouthHeld()); return true;
                case "KeySprint": PillGlyph(r, "L3", Joy.LeftStickClick()); return true;
                case "KeyInteract": Glyph(r, new Color(0.30f, 0.60f, 1.00f), "X", Joy.WestHeld()); return true;
                case "KeyUse": Glyph(r, new Color(1.00f, 0.85f, 0.25f), "Y", Joy.NorthHeld()); return true;
                case "KeyDrop": Glyph(r, new Color(1.00f, 0.32f, 0.30f), "B", Joy.EastHeld()); return true;
                case "KeyView": PillGlyph(r, "R3", Joy.RightStickClickHeld()); return true;
                case "KeyPointer": PillGlyph(r, "LB", Joy.LeftShoulderHeld()); return true;
                case "KeyPushToTalk": IconGlyph(r, ShareIcon(), Joy.ShareHeld()); return true;
                default: handled = false; return false;
            }
        }

        static void DrawControlsIcons()
        {
            try
            {
                if (MeowgicXboxJoystickPlugin.CfgControlsIcons == null || !MeowgicXboxJoystickPlugin.CfgControlsIcons.Value) return;
                if (MeowgicXboxJoystickPlugin.CfgEnabled == null || !MeowgicXboxJoystickPlugin.CfgEnabled.Value) return;
                bool conn = false;
                try { conn = Joy.Connected; } catch { }
                if (!conn || _bindings.Count == 0) return;
                var oldBg = GUI.backgroundColor;
                try
                {
                    foreach (var b in _bindings)
                    {
                        try
                        {
                            var comp = b as Component;
                            if (comp == null || !comp.gameObject.activeInHierarchy) continue;
                            string action = _fKkbAction != null ? _fKkbAction.GetValue(b) as string : null;
                            if (string.IsNullOrEmpty(action)) continue;
                            object textObj = _fKkbText != null ? _fKkbText.GetValue(b) : null;
                            var textComp = textObj as Component;
                            if (textComp == null) continue;
                            var rt = textComp.GetComponent<RectTransform>();
                            if (rt == null) continue;
                            Canvas canvas = textComp.GetComponentInParent<Canvas>();
                            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                            var corners = new Vector3[4];
                            rt.GetWorldCorners(corners);
                            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                            for (int i = 0; i < 4; i++)
                            {
                                Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                                float x = sp.x, y = Screen.height - sp.y;
                                if (x < minX) minX = x; if (x > maxX) maxX = x;
                                if (y < minY) minY = y; if (y > maxY) maxY = y;
                            }
                            float wdt = maxX - minX, hgt = maxY - minY;
                            if (wdt < 6f || hgt < 6f) continue;
                            if (maxX < 0 || minX > Screen.width || maxY < 0 || minY > Screen.height) continue;
                            float icon = Mathf.Min(hgt * 0.94f, 40f);
                            if (icon < 12f) icon = 12f;
                            var irect = new Rect(minX + (wdt - icon) / 2f, minY + (hgt - icon) / 2f, icon, icon);
                            bool handled;
                            // cobre o rotulo do teclado antes de desenhar o glifo
                            GUI.backgroundColor = new Color(0.03f, 0.03f, 0.05f, 0.92f);
                            GUI.Box(new Rect(minX, minY, wdt, hgt), "");
                            GUI.backgroundColor = oldBg;
                            ActionGlyph(action, irect, out handled);
                        }
                        catch { }
                    }
                }
                finally { GUI.backgroundColor = oldBg; }
            }
            catch { }
        }

        void Update()
        {
            try { Joy.PollConnection(); } catch { }
            try
            {
                if (MeowgicXboxJoystickPlugin.CfgTogglePromptsKey != null
                    && MeowgicXboxJoystickPlugin.CfgTogglePromptsKey.Value.IsDown())
                    _forcedHidden = !_forcedHidden;
            }
            catch { }
            // expiracao do rumble tambem aqui (o Update do plugin pode parar
            // apos a troca de cena; o deste objeto nao)
            if (Joy.RumbleUntil > 0f && Time.time >= Joy.RumbleUntil)
            {
                Joy.RumbleUntil = 0f;
                try { Joy.Gamepad?.SetMotorSpeeds(0f, 0f); } catch { }
            }
            TickMenuCursor();
            try { RefreshBindings(); } catch { }
        }

        // ---- cursor de menu com o joystick ----------------------------------
        // Quando um menu esta aberto (cursor do jogo visivel ou jogo pausado),
        // o stick direito vira o mouse: move (SetCursorPos), A/RT clica
        // (mouse_event) e o D-pad rola (wheel). Via user32 - o jogo roda sob
        // Proton/Wine, onde essas APIs funcionam; se falharem, desliga sozinho.
        [StructLayout(LayoutKind.Sequential)]
        struct NativePoint { public int X, Y; }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out NativePoint lpPoint);
        [DllImport("user32.dll")]
        static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

        static bool _nativeCursorFailed, _cursorInit, _clickHeld, _wheelUpWas, _wheelDownWas, _isFlipY;
        static float _cvx, _cvy;
        static int _cursorFailCount;
        static int _lastCursorFrame = -1;
        // navegacao do menu principal (selecao EventSystem)
        static bool _menuWasOpen;
        static int _selIndex = -1, _navBandY;
        static bool _navUpWas, _navDownWas, _aWas;

        static void WheelEdge(bool pressedNow, ref bool was, int delta)
        {
            if (pressedNow && !was) mouse_event(0x0800, 0, 0, unchecked((uint)delta), UIntPtr.Zero);
            was = pressedNow;
        }

        // Menu principal do jogo: D-pad/stick sobe-desce a selecao entre os
        // Menu.buttons (EventSystem) e A/RT confirma o selecionado - sem
        // depender do cursor do SO (que o proprio jogo esconde/liga).
        static int MainNavFirstActive(object[] btns)
        {
            for (int i = 0; i < btns.Length; i++)
            {
                var c = btns[i] as Component;
                if (c != null && c.gameObject.activeInHierarchy) return i;
            }
            return btns.Length > 0 ? 0 : -1;
        }

        static void MainNavApplySel(object[] btns)
        {
            if (btns == null || btns.Length == 0 || _selIndex < 0 || _selIndex >= btns.Length) return;
            var c = btns[_selIndex] as Component;
            if (c != null) Joy.SetUiSelected(c.gameObject);
        }

        static void MainNavMove(object[] btns, int delta)
        {
            if (btns == null || btns.Length == 0) return;
            int n = btns.Length;
            int start = _selIndex < 0 ? MainNavFirstActive(btns) : _selIndex;
            for (int step = 1; step <= n; step++)
            {
                int idx = ((start + delta * step) % n + n) % n;
                var c = btns[idx] as Component;
                if (c != null && c.gameObject.activeInHierarchy) { _selIndex = idx; break; }
                if (step == n) _selIndex = idx;
            }
            MainNavApplySel(btns);
        }

        static void TickMainMenuNav(Gamepad gp, Vector2 rs)
        {
            var btns = Joy.MainMenuButtons();
            if (btns == null || btns.Length == 0) return;
            if (!_menuWasOpen)
            {
                _menuWasOpen = true;
                _selIndex = MainNavFirstActive(btns);
                _navBandY = 0; _navUpWas = false; _navDownWas = false; _aWas = false;
                MainNavApplySel(btns);
                try { MeowgicXboxJoystickPlugin.Log.LogInfo("[XboxJoystick] menu principal detectado: navegacao por selecao ligada (D-pad/stick muda, A confirma)."); } catch { }
            }
            // D-pad (bordas)
            bool upNow = false, downNow = false;
            if (gp != null)
            {
                try { upNow = gp.dpad.up.wasPressedThisFrame; downNow = gp.dpad.down.wasPressedThisFrame; } catch { }
            }
            if (upNow && !_navUpWas) MainNavMove(btns, -1);
            if (downNow && !_navDownWas) MainNavMove(btns, 1);
            _navUpWas = upNow; _navDownWas = downNow;
            // stick vertical com histerese (flick)
            int band = rs.y > 0.55f ? 1 : (rs.y < -0.55f ? -1 : 0);
            if (band != 0 && _navBandY == 0) MainNavMove(btns, band > 0 ? -1 : 1);
            if (Mathf.Abs(rs.y) < 0.35f) _navBandY = 0; else if (band != 0) _navBandY = band;
            // A / RT confirma o selecionado
            bool held = false;
            if (gp != null)
            {
                try { held = gp.buttonSouth.isPressed || gp.rightTrigger.ReadValue() > 0.35f; } catch { }
            }
            if (!held) { try { held = Joy.SouthHeld(); } catch { } }
            if (held && !_aWas && _selIndex >= 0 && _selIndex < btns.Length)
            {
                Joy.InvokeButtonClick(btns[_selIndex]);
                try { MeowgicXboxJoystickPlugin.Log.LogInfo("[XboxJoystick] menu principal: botao selecionado acionado pelo controle."); } catch { }
            }
            _aWas = held;
        }

        internal static void TickMenuCursor()
        {
            if (_lastCursorFrame == Time.frameCount) return; // plugin Update + HUD Update chamam no mesmo frame
            _lastCursorFrame = Time.frameCount;
            if (_nativeCursorFailed) return;
            try
            {
                if (MeowgicXboxJoystickPlugin.CfgMenuCursor == null || !MeowgicXboxJoystickPlugin.CfgMenuCursor.Value) return;
                bool mainMenu = false, settingsOpen = false;
                try { mainMenu = Joy.GameMenuActive(); settingsOpen = mainMenu && Joy.SettingsMenuActive(); } catch { }
                bool mainNav = mainMenu && !settingsOpen;
                bool menuOpen = mainNav;
                try { menuOpen = menuOpen || Cursor.visible || Time.timeScale <= 0f; } catch { }
                if (!menuOpen) { _cursorInit = false; _clickHeld = false; _menuWasOpen = false; _aWas = false; return; }
                var gp = Joy.Gamepad;
                if (gp == null && !Joy.Connected) return;

                Vector2 rs = gp != null ? Joy.RadialDeadzone(gp.rightStick.ReadValue(), 0.15f) : Vector2.zero;
                if (rs.magnitude < 0.05f && gp != null)
                    rs = Joy.RadialDeadzone(gp.leftStick.ReadValue(), 0.15f) * 0.85f;

                if (mainNav) TickMainMenuNav(gp, rs);
                else _menuWasOpen = false;

                // Coordenadas internas LEGACY (origem inferior-esquerda, como
                // Input.mousePosition). O warp do InputSystem pode ter origem
                // Y invertida: detectamos uma vez comparando com o legacy.
                if (!_cursorInit)
                {
                    try
                    {
                        Vector2 lp3 = UnityEngine.Input.mousePosition;
                        _cvx = lp3.x; _cvy = lp3.y;
                        var mc = Mouse.current;
                        if (mc != null)
                        {
                            Vector2 isp = mc.position.ReadValue();
                            float dSame = Mathf.Abs(isp.y - lp3.y);
                            float dFlip = Mathf.Abs(isp.y - (Screen.height - lp3.y));
                            _isFlipY = dFlip < dSame;
                        }
                    }
                    catch { _cvx = Screen.width / 2f; _cvy = Screen.height / 2f; }
                    _cursorInit = true;
                }
                float dt = Time.unscaledDeltaTime;
                if (dt <= 0f) dt = 0.016f;
                float sp = MeowgicXboxJoystickPlugin.CfgMenuCursorSpeed.Value;
                _cvx += rs.x * sp * dt;
                _cvy += rs.y * sp * dt; // legacy: stick para cima = cursor para cima
                _cvx = Mathf.Clamp(_cvx, 0f, Mathf.Max(1, Screen.width));
                _cvy = Mathf.Clamp(_cvy, 0f, Mathf.Max(1, Screen.height));
                if (rs.sqrMagnitude > 0.0004f)
                {
                    bool warped = false;
                    try
                    {
                        var mc = Mouse.current;
                        if (mc != null)
                        {
                            float wy = _isFlipY ? Screen.height - _cvy : _cvy;
                            mc.WarpCursorPosition(new Vector2(_cvx, wy));
                            warped = true;
                        }
                    }
                    catch { }
                    // fallback Windows (coords do desktop, origem superior-esquerda)
                    int hostW = Screen.currentResolution.width > 0 ? Screen.currentResolution.width : Screen.width;
                    int hostH = Screen.currentResolution.height > 0 ? Screen.currentResolution.height : Screen.height;
                    float sx = Screen.width > 0 ? (float)hostW / Screen.width : 1f;
                    float sy = Screen.height > 0 ? (float)hostH / Screen.height : 1f;
                    int hx = Mathf.RoundToInt(_cvx * sx);
                    int hy = Mathf.RoundToInt(hostH - _cvy * sy);
                    bool nativeOk = false;
                    try { nativeOk = SetCursorPos(hx, hy); } catch { }
                    if (!warped && !nativeOk)
                    {
                        _cursorFailCount++;
                        if (_cursorFailCount > 90)
                        {
                            _nativeCursorFailed = true;
                            try { MeowgicXboxJoystickPlugin.Log.LogWarning("[XboxJoystick] cursor de menu indisponivel (warp+SetCursorPos falharam) - use o mouse nos menus."); } catch { }
                            return;
                        }
                    }
                    else _cursorFailCount = 0;
                }

                bool held = false;
                if (gp != null)
                {
                    try { held = gp.buttonSouth.isPressed || gp.rightTrigger.ReadValue() > 0.35f; } catch { }
                }
                if (!held) { try { held = Joy.SouthHeld(); } catch { } }
                // No menu principal o A confirma o botao SELECIONADO (TickMainMenuNav);
                // o clique do SO fica para os demais menus (pausa/settings/mod menus).
                if (!mainNav && held && !_clickHeld)
                {
                    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // LEFTDOWN
                    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); // LEFTUP
                }
                _clickHeld = held;

                if (!mainNav && gp != null)
                {
                    try
                    {
                        var d = gp.dpad;
                        WheelEdge(d.up.wasPressedThisFrame, ref _wheelUpWas, 120);
                        WheelEdge(d.down.wasPressedThisFrame, ref _wheelDownWas, -120);
                    }
                    catch { }
                }
            }
            catch
            {
                _nativeCursorFailed = true;
                try { MeowgicXboxJoystickPlugin.Log.LogWarning("[XboxJoystick] cursor de menu indisponivel nesta plataforma."); } catch { }
            }
        }

        static bool ShouldShow()
        {
            if (MeowgicXboxJoystickPlugin.CfgEnabled == null || !MeowgicXboxJoystickPlugin.CfgEnabled.Value) return false;
            if (!MeowgicXboxJoystickPlugin.CfgShowPrompts.Value || _forcedHidden) return false;
            bool c = false;
            try { c = Joy.Connected; } catch { }
            if (!c) return false;
            if (MeowgicXboxJoystickPlugin.CfgPromptsStayVisible.Value) return true;
            return Time.time - Joy.LastConnectTime < MeowgicXboxJoystickPlugin.CfgPromptSeconds.Value;
        }

        static Texture2D Circle(string key, Color col)
        {
            Texture2D t;
            if (_circleTex.TryGetValue(key, out t) && t != null) return t;
            const int S = 64;
            t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            float c = S / 2f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = x - c, dy = y - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / c;
                    Color32 v = new Color32(0, 0, 0, 0);
                    if (d <= 1f)
                    {
                        float shade = d > 0.82f ? 0.72f : 1f; // bordinha mais escura
                        v = new Color32((byte)(col.r * 255f * shade), (byte)(col.g * 255f * shade), (byte)(col.b * 255f * shade), 255);
                    }
                    px[y * S + x] = v;
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            _circleTex[key] = t;
            return t;
        }

        // Padrao Xbox Series: botao escuro com anel colorido e a LETRA na cor
        // do botao (A verde, B vermelho, X azul, Y amarelo) - nao fundo colorido.
        static void Glyph(Rect r, Color letterCol, string letter, bool pressed)
        {
            var oldCol = GUI.color;
            try
            {
                if (pressed)
                {
                    GUI.color = new Color(1.4f, 1.4f, 1.4f, 1f);
                    var ring = new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6);
                    GUI.DrawTexture(ring, Circle("ring", new Color(1f, 1f, 1f, 0.9f)));
                }
                GUI.color = oldCol;
                // anel colorido (fundo) + circulo escuro por cima
                GUI.DrawTexture(r, Circle("rim" + letterCol.r.ToString("0.00") + letterCol.g.ToString("0.00"), letterCol));
                var inner = new Rect(r.x + 2.5f, r.y + 2.5f, r.width - 5f, r.height - 5f);
                GUI.DrawTexture(inner, Circle("face-dark", new Color(0.075f, 0.075f, 0.09f)));
                var st = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = Mathf.RoundToInt(r.height * (letter.Length > 1 ? 0.36f : 0.60f)),
                    fontStyle = FontStyle.Bold,
                };
                st.normal.textColor = pressed ? Color.white : letterCol;
                GUI.Label(r, letter, st);
            }
            finally { GUI.color = oldCol; }
        }

        // Botao de ombro/clique (LB, RB, R3): pastilha escura com texto branco
        static void PillGlyph(Rect r, string text, bool pressed)
        {
            var oldCol = GUI.color;
            try
            {
                if (pressed)
                {
                    GUI.color = new Color(1.4f, 1.4f, 1.4f, 1f);
                    var ring = new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6);
                    GUI.DrawTexture(ring, Circle("ring", new Color(1f, 1f, 1f, 0.9f)));
                }
                GUI.color = oldCol;
                GUI.DrawTexture(r, Circle("pill-dark", new Color(0.13f, 0.13f, 0.16f)));
                var st = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = Mathf.RoundToInt(r.height * 0.38f),
                    fontStyle = FontStyle.Bold,
                };
                st.normal.textColor = pressed ? new Color(1f, 0.95f, 0.6f) : new Color(0.92f, 0.92f, 0.92f);
                GUI.Label(r, text, st);
            }
            finally { GUI.color = oldCol; }
        }

        static void DrawThickLine(Color32[] px, int S, int x0, int y0, int x1, int y1, Color32 col, int thick)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 1);
            int h = thick / 2;
            for (int i = 0; i <= steps; i++)
            {
                int cx = x0 + (x1 - x0) * i / steps;
                int cy = y0 + (y1 - y0) * i / steps;
                for (int dy = -h; dy <= h; dy++)
                    for (int dx = -h; dx <= h; dx++)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (x >= 0 && x < S && y >= 0 && y < S) px[y * S + x] = col;
                    }
            }
        }

        static Texture2D IconTex(string key, Action<Color32[], int> draw)
        {
            Texture2D t;
            if (_circleTex.TryGetValue(key, out t) && t != null) return t;
            const int S = 64;
            t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            draw(px, S);
            t.SetPixels32(px);
            t.Apply(false, true);
            _circleTex[key] = t;
            return t;
        }

        // Glifo Menu do Xbox Series: tres linhas horizontais (hamburger)
        static Texture2D MenuIcon()
        {
            return IconTex("icon-menu", (px, S) =>
            {
                var white = new Color32(235, 235, 235, 255);
                foreach (int y in new[] { 20, 32, 44 })
                    DrawThickLine(px, S, 16, y, 48, y, white, 5);
            });
        }

        // Glifo Share do Xbox Series: seta para cima saindo da bandeja
        static Texture2D ShareIcon()
        {
            return IconTex("icon-share", (px, S) =>
            {
                var white = new Color32(235, 235, 235, 255);
                DrawThickLine(px, S, 32, 22, 32, 46, white, 5);      // haste (y alto = cima na textura)
                DrawThickLine(px, S, 32, 48, 21, 36, white, 5);      // ponta
                DrawThickLine(px, S, 32, 48, 43, 36, white, 5);      // ponta
                DrawThickLine(px, S, 16, 20, 48, 20, white, 5);      // bandeja
                DrawThickLine(px, S, 16, 20, 16, 12, white, 5);      // borda esq.
                DrawThickLine(px, S, 48, 20, 48, 12, white, 5);      // borda dir.
            });
        }

        static void IconGlyph(Rect r, Texture2D icon, bool pressed)
        {
            var oldCol = GUI.color;
            try
            {
                if (pressed)
                {
                    GUI.color = new Color(1.4f, 1.4f, 1.4f, 1f);
                    var ring = new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6);
                    GUI.DrawTexture(ring, Circle("ring", new Color(1f, 1f, 1f, 0.9f)));
                }
                GUI.color = oldCol;
                GUI.DrawTexture(r, Circle("face-dark", new Color(0.075f, 0.075f, 0.09f)));
                var ic = new Rect(r.x + r.width * 0.22f, r.y + r.height * 0.22f, r.width * 0.56f, r.height * 0.56f);
                GUI.DrawTexture(ic, icon);
            }
            finally { GUI.color = oldCol; }
        }

        static void StickGlyph(Rect r, Vector2 axis, bool clicked)
        {
            GUI.DrawTexture(r, Circle("stick-rim", new Color(0.42f, 0.42f, 0.46f)));
            var mid = new Rect(r.x + 2.5f, r.y + 2.5f, r.width - 5f, r.height - 5f);
            GUI.DrawTexture(mid, Circle("stick", new Color(0.13f, 0.13f, 0.16f)));
            var inner = new Rect(
                r.x + r.width * 0.30f + axis.x * r.width * 0.14f,
                r.y + r.height * 0.30f - axis.y * r.height * 0.14f,
                r.width * 0.40f, r.height * 0.40f);
            GUI.DrawTexture(inner, Circle(clicked ? "stickhot" : "stickin",
                clicked ? new Color(1f, 0.85f, 0.30f) : new Color(0.45f, 0.45f, 0.50f)));
        }

        void OnGUI()
        {
            try { DrawControlsIcons(); } catch { }
            if (!ShouldShow()) return;
            int oldFs = GUI.skin.label.fontSize;
            var oldBg = GUI.backgroundColor;
            float fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.018f), 12f, 18f);
            GUI.skin.label.fontSize = Mathf.RoundToInt(fs);
            try
            {
                float w = Mathf.Clamp(Screen.width * 0.24f, 340f, 470f);
                float rowH = 30f;
                int rows = 11;
                float h = 34f + rows * rowH + 8f;
                var panel = new Rect(10, Screen.height - h - 10, w, h);
                GUI.backgroundColor = new Color(0.04f, 0.04f, 0.07f, 0.82f);
                GUI.Box(panel, "");
                GUI.backgroundColor = oldBg;
                if (!_drawLogged)
                {
                    _drawLogged = true;
                    try { MeowgicXboxJoystickPlugin.Log.LogInfo("[XboxJoystick] painel de botoes desenhado na tela (se nao estiver vendo, confira ShowButtonPrompts/F11)."); } catch { }
                }

                var titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
                titleStyle.normal.textColor = new Color(0.75f, 0.95f, 0.75f);
                string dev = string.IsNullOrEmpty(Joy.DeviceName) ? "Controle conectado" : Joy.DeviceName;
                if (dev.Length > 34) dev = dev.Substring(0, 34);
                GUI.Label(new Rect(panel.x + 10, panel.y + 4, w - 20, 24), dev + " conectado", titleStyle);

                float y = panel.y + 32f;
                Vector2 ls = Vector2.zero, rs = Vector2.zero;
                try { ls = Joy.LeftStick(); rs = Joy.RightStick(); } catch { }
                bool r3mode = MeowgicXboxJoystickPlugin.CfgCameraToggleR3.Value;

                Action<Rect, string> rowLabel = (rr, txt) =>
                {
                    var st = GUI.skin.label;
                    GUI.Label(new Rect(rr.x + 44, rr.y + 4, rr.width - 48, 22), txt, st);
                };

                var r1 = new Rect(panel.x + 8, y, 26, 26); StickGlyph(r1, ls, Joy.LeftStickClick()); rowLabel(r1, "Mover (+ D-pad) — borda/L3: correr"); y += rowH;
                var r2 = new Rect(panel.x + 8, y, 26, 26); StickGlyph(r2, rs, Joy.RightStickClickHeld()); rowLabel(r2, "Camera / mira"); y += rowH;
                var r3 = new Rect(panel.x + 8, y, 26, 26); PillGlyph(r3, "R3", r3mode && Joy.RightStickClickHeld()); rowLabel(r3, r3mode ? "Trocar camera (1a/3a pessoa)" : "(CameraToggleOnR3 off)"); y += rowH;
                var r4 = new Rect(panel.x + 8, y, 26, 26); Glyph(r4, new Color(0.30f, 0.85f, 0.30f), "A", Joy.SouthHeld()); rowLabel(r4, "Pular"); y += rowH;
                var r5 = new Rect(panel.x + 8, y, 26, 26); Glyph(r5, new Color(0.30f, 0.60f, 1.00f), "X", Joy.WestHeld()); rowLabel(r5, "Interagir (pegar / ler pergaminho)"); y += rowH;
                var r6 = new Rect(panel.x + 8, y, 26, 26); Glyph(r6, new Color(1.00f, 0.85f, 0.25f), "Y", Joy.NorthHeld()); rowLabel(r6, "Usar item (ou RB)"); y += rowH;
                var r7 = new Rect(panel.x + 8, y, 26, 26); Glyph(r7, new Color(1.00f, 0.32f, 0.30f), "B", Joy.EastHeld()); rowLabel(r7, "Soltar item"); y += rowH;
                var r8 = new Rect(panel.x + 8, y, 26, 26); PillGlyph(r8, "RB", Joy.RightShoulderHeld()); rowLabel(r8, "Usar item (com Y)"); y += rowH;
                var r9 = new Rect(panel.x + 8, y, 26, 26); PillGlyph(r9, "LB", Joy.LeftShoulderHeld()); rowLabel(r9, "Ponteiro"); y += rowH;
                var r10 = new Rect(panel.x + 8, y, 26, 26); IconGlyph(r10, ShareIcon(), Joy.ShareHeld()); rowLabel(r10, "Share: push-to-talk (falar a magia)"); y += rowH;
                var r11 = new Rect(panel.x + 8, y, 26, 26); IconGlyph(r11, MenuIcon(), Joy.MenuHeld()); rowLabel(r11, "Menu: pausar / Esc"); y += rowH;
            }
            finally
            {
                GUI.skin.label.fontSize = oldFs;
                GUI.backgroundColor = oldBg;
            }
        }
    }
}
