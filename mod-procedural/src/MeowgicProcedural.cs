// MeowgicProcedural - controle da geracao procedural de fases do Meowgic.
//
// Como funciona (engenharia reversa de Assembly-CSharp.dll):
//   * O jogo ja e procedural: GeneratorPathBuilder (no prefab do level) monta
//     a fase em OnEnable a partir de GameLogic.Seed (NetworkVariable, sorteio
//     vanilla de 1..99 em _NewSeedServer) + GameLogic.Level. Tiles sao
//     Object.Instantiate LOCAIS e deterministas via System.Random(seed),
//     logo a seed/level replicados sao a sincronizacao da geracao.
//   * Este mod: (1) sobrescreve a Seed com valor customizado no servidor
//     (postfix em _NewSeedServer) - em coop isso replica ate p/ cliente sem
//     mod; (2) ajusta parametros publicos do GeneratorPathBuilder e dos
//     GeneratorPath/GeneratorTile do level em postfix no Awake do builder
//     (antes do OnEnable que dispara o Build). Parametros fora da seed NAO
//     sao networked: em coop exigem o mod com a mesma config em todos.
//
// Menu IMGUI na tecla F9 (configuravel): seed fixa/texto/sorteio, incrementar
// por level, n. de caminhos, fator de comprimento/inimigos dos caminhos,
// MaxEnemies/EnemyDistance/decorCount do builder, pesos aleatorios de tiles.

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MeowgicProcedural
{
    [BepInPlugin(PluginGuid, "Meowgic - Gerador Procedural de Fases", PluginVersion)]
    public class MeowgicProceduralPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.procedural";
        public const string PluginVersion = "1.1.0";

        internal static ManualLogSource Log;
        internal static MeowgicProceduralPlugin PluginInstance;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<KeyboardShortcut> KeyMenu;
        internal static ConfigEntry<bool> UseCustomSeed;
        internal static ConfigEntry<int> CustomSeed;
        internal static ConfigEntry<bool> IncrementSeedPerLevel;
        internal static ConfigEntry<bool> OverridePathCount;
        internal static ConfigEntry<int> PathCount;
        internal static ConfigEntry<bool> ShuffleSequence;
        internal static ConfigEntry<bool> ShuffleKeepEnds;
        internal static ConfigEntry<float> PathLengthFactor;
        internal static ConfigEntry<float> PathEnemiesFactor;
        internal static ConfigEntry<bool> OverrideMaxEnemies;
        internal static ConfigEntry<int> MaxEnemies;
        internal static ConfigEntry<bool> OverrideEnemyDistance;
        internal static ConfigEntry<float> EnemyDistance;
        internal static ConfigEntry<bool> OverrideDecorCount;
        internal static ConfigEntry<int> DecorCount;
        internal static ConfigEntry<bool> RandomEnemiesOnPaths;
        internal static ConfigEntry<bool> RandomizeTileWeights;

        void Awake()
        {
            PluginInstance = this;
            Log = Logger;
            Enabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o mod inteiro.");
            KeyMenu = Config.Bind("Interface", "ToggleMenuKey", new KeyboardShortcut(KeyCode.F9),
                "Tecla que abre/fecha o menu do gerador procedural.");
            UseCustomSeed = Config.Bind("Seed", "UseCustomSeed", true,
                "true = sobrescreve a seed sorteada pelo servidor (1..99) pela CustomSeed (qualquer int != 0). Em coop a seed replica p/ clientes sem mod.");
            CustomSeed = Config.Bind("Seed", "CustomSeed", 424242,
                "Seed fixa usada quando UseCustomSeed=true (0 vira 1; seed 0 = builder aborta a geracao).");
            IncrementSeedPerLevel = Config.Bind("Seed", "IncrementSeedPerLevel", false,
                "true = seed efetiva = CustomSeed + GameLogic.Level (cada fase uma variacao da seed base).");
            OverridePathCount = Config.Bind("Geracao", "OverridePathCount", false,
                "true = forca GeneratorPathBuilder.Length (n. de caminhos). Ignorado em levels com sequence[] (o jogo recalcula Length da sequencia).");
            PathCount = Config.Bind("Geracao", "PathCount", 8, "Numero de caminhos quando OverridePathCount=true. Em level com sequence[] vira truncamento da sequencia (mantendo inicio/fim se ShuffleKeepEnds).");
            ShuffleSequence = Config.Bind("Geracao", "ShuffleSequence", true,
                "true = embaralha a ordem dos GeneratorPathSequence do level (deterministico pela seed efetiva) e libera noRandom dos entries. Sem isso a ordem vem fixa do prefab: a maioria dos entries tem 1 unico path ou noRandom=true, entao a macro-estrutura nunca muda.");
            ShuffleKeepEnds = Config.Bind("Geracao", "ShuffleKeepEnds", true,
                "true = mantem o primeiro e o ultimo entry da sequencia fixos ao embaralhar/truncar (inicio/fim do trajeto).");
            PathLengthFactor = Config.Bind("Geracao", "PathLengthFactor", 1f,
                "Multiplica lengthMin/lengthMax de cada GeneratorPath (0.5-3; 1 = original).");
            PathEnemiesFactor = Config.Bind("Geracao", "PathEnemiesFactor", 1f,
                "Multiplica maxEnemies de cada GeneratorPath (0-3; 1 = original).");
            OverrideMaxEnemies = Config.Bind("Geracao", "OverrideMaxEnemies", false,
                "true = forca GeneratorPathBuilder.MaxEnemies (teto global de inimigos gerados).");
            MaxEnemies = Config.Bind("Geracao", "MaxEnemies", 15, "MaxEnemies do builder quando OverrideMaxEnemies=true.");
            OverrideEnemyDistance = Config.Bind("Geracao", "OverrideEnemyDistance", false,
                "true = forca GeneratorPathBuilder.EnemyDistance (distancia p/ um GeneratedEnemy spawnar perto do jogador).");
            EnemyDistance = Config.Bind("Geracao", "EnemyDistance", 60f, "EnemyDistance do builder quando OverrideEnemyDistance=true.");
            OverrideDecorCount = Config.Bind("Geracao", "OverrideDecorCount", false,
                "true = forca GeneratorPathBuilder.decorCount (quantidade de decoracao espalhada).");
            DecorCount = Config.Bind("Geracao", "DecorCount", 150, "decorCount do builder quando OverrideDecorCount=true.");
            RandomEnemiesOnPaths = Config.Bind("Geracao", "RandomEnemiesOnPaths", false,
                "true = liga randomEnemies em todos os GeneratorPath (sorteia quais inimigos do tile sobrevivem ate maxEnemies).");
            RandomizeTileWeights = Config.Bind("Remix", "RandomizeTileWeights", false,
                "true = sorteia chance (1..4) de cada GeneratorTile do level (remix de pesos). SOLO: em coop dessincroniza se nem todos tiverem o mod/config.");

            var harmony = new Harmony(PluginGuid);
            try
            {
                ProceduralPatches.PatchAll(harmony);
                Log.LogInfo("[Procedural] patches aplicados (GameLogic._NewSeedServer, GeneratorPathBuilder.OnEnable, ActiveUpdate).");
            }
            catch (Exception ex)
            {
                Log.LogError("[Procedural] falha ao aplicar patches: " + ex);
            }
            Log.LogInfo("[Procedural] carregado. F9 = menu do gerador (seed customizada replicada no host; parametros de geracao valem na proxima ativacao de level).");
        }
    }

    // --------------------------------------------------------------- patches
    internal static class ProceduralPatches
    {
        public static void PatchAll(Harmony harmony)
        {
            var cpc = ProceduralRuntime.FindType("ControllerPlayerCharacter");
            var active = cpc != null ? AccessTools.Method(cpc, "ActiveUpdate") : null;
            if (active != null) harmony.Patch(active, postfix: new HarmonyMethod(typeof(ProceduralPatches), nameof(ActiveUpdatePostfix)));

            ProceduralRuntime.GameLogicType = ProceduralRuntime.FindType("GameLogic");
            var newSeed = ProceduralRuntime.GameLogicType != null
                ? AccessTools.Method(ProceduralRuntime.GameLogicType, "_NewSeedServer") : null;
            if (newSeed != null) harmony.Patch(newSeed, postfix: new HarmonyMethod(typeof(ProceduralPatches), nameof(NewSeedPostfix)));

            var builder = ProceduralRuntime.FindType("GeneratorPathBuilder");
            var onEnable = builder != null ? AccessTools.Method(builder, "OnEnable") : null;
            if (onEnable != null) harmony.Patch(onEnable, prefix: new HarmonyMethod(typeof(ProceduralPatches), nameof(BuilderOnEnablePrefix)));
        }

        public static void ActiveUpdatePostfix()
        {
            if (!MeowgicProceduralPlugin.Enabled.Value) return;
            ProceduralRuntime.Tick();
        }

        public static void NewSeedPostfix(object __instance)
        {
            try { ProceduralRuntime.ApplyCustomSeed(__instance); } catch { }
        }

        public static void BuilderOnEnablePrefix(object __instance)
        {
            // Captura os originais do builder ANTES de qualquer outro mod
            // (torre) escalar no mesmo prefixo: restaura sempre para o
            // valor do prefab, nunca para o valor ja escalado.
            try { ProceduralRuntime.CaptureBuilderOriginals(__instance); } catch { }
            try { ProceduralRuntime.ApplyBuilderTweaks(__instance); } catch { }
        }
    }

    // --------------------------------------------------------------- runtime
    internal static class ProceduralRuntime
    {
        public static Type GameLogicType;
        static Type _charBase, _pathType, _tileType;
        static MethodInfo _mActivePlayer, _mGetSeed, _mGetLevel, _mSetNewSeed;
        static FieldInfo _fSeedVar;
        static FieldInfo _fBLength, _fBMaxEnemies, _fBEnemyDistance, _fBDecorCount, _fBTestSeed, _fBSequence, _fBStart, _fBPathsArr, _fBEnd;
        static FieldInfo _fPLengthMin, _fPLengthMax, _fPMaxEnemies, _fPRandomEnemies, _fPAll;
        static FieldInfo _fTileChance;
        static bool _cached;
        static object _localPlayer;
        static int _lastTickFrame = -1;
        static float _nextStatusRefresh;
        // originais capturados na 1a ativacao: cada OnEnable restaura e reaplica
        // a config atual (idempotente, sem compor fatores a cada fase)
        static readonly Dictionary<int, object[]> _builderOriginals = new Dictionary<int, object[]>();
        static readonly Dictionary<int, Array> _builderOriginalSequence = new Dictionary<int, Array>();
        static readonly Dictionary<int, object[]> _pathOriginals = new Dictionary<int, object[]>();
        static readonly Dictionary<int, Component> _builderRefs = new Dictionary<int, Component>();
        static readonly Dictionary<int, Component> _pathRefs = new Dictionary<int, Component>();
        static readonly Dictionary<int, int> _tileOriginalChance = new Dictionary<int, int>();
        static readonly Dictionary<object, bool> _seqOriginalNoRandom = new Dictionary<object, bool>();

        public static string StatusSeed = "?";
        public static string StatusLevel = "?";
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
            if (GameLogicType == null) GameLogicType = FindType("GameLogic");
            _charBase = FindType("CharacterBase");
            _pathType = FindType("GeneratorPath");
            _tileType = FindType("GeneratorTile");
            var builderType = FindType("GeneratorPathBuilder");
            if (GameLogicType != null)
            {
                _fSeedVar = AccessTools.Field(GameLogicType, "Seed");
                _mGetSeed = AccessTools.Method(GameLogicType, "GetSeed");
                _mGetLevel = AccessTools.Method(GameLogicType, "GetLevel");
                _mSetNewSeed = AccessTools.Method(GameLogicType, "SetNewSeed");
            }
            if (_charBase != null) _mActivePlayer = AccessTools.Method(_charBase, "ActivePlayer");
            if (builderType != null)
            {
                _fBLength = AccessTools.Field(builderType, "Length");
                _fBMaxEnemies = AccessTools.Field(builderType, "MaxEnemies");
                _fBEnemyDistance = AccessTools.Field(builderType, "EnemyDistance");
                _fBDecorCount = AccessTools.Field(builderType, "decorCount");
                _fBTestSeed = AccessTools.Field(builderType, "testSeed");
                _fBSequence = AccessTools.Field(builderType, "sequence");
                _fBStart = AccessTools.Field(builderType, "start");
                _fBPathsArr = AccessTools.Field(builderType, "paths");
                _fBEnd = AccessTools.Field(builderType, "end");
            }
            if (_pathType != null)
            {
                _fPLengthMin = AccessTools.Field(_pathType, "lengthMin");
                _fPLengthMax = AccessTools.Field(_pathType, "lengthMax");
                _fPMaxEnemies = AccessTools.Field(_pathType, "maxEnemies");
                _fPRandomEnemies = AccessTools.Field(_pathType, "randomEnemies");
                _fPAll = AccessTools.Field(_pathType, "All");
            }
            if (_tileType != null) _fTileChance = AccessTools.Field(_tileType, "chance");
            MeowgicProceduralPlugin.Log.LogInfo("[Procedural] tipos: GameLogic=" + (GameLogicType != null) +
                " SeedVar=" + (_fSeedVar != null) + " Builder=" + (builderType != null) +
                " Path=" + (_pathType != null) + " Tile=" + (_tileType != null) + ".");
        }

        static int CallStaticInt(MethodInfo m)
        {
            try { return m != null ? (int)m.Invoke(null, null) : 0; } catch { return 0; }
        }

        // ---- seed ----------------------------------------------------------
        public static int EffectiveSeed()
        {
            int s = MeowgicProceduralPlugin.CustomSeed.Value;
            if (MeowgicProceduralPlugin.IncrementSeedPerLevel.Value) s += CallStaticInt(_mGetLevel);
            if (s == 0) s = 1; // seed 0 faz o GeneratorPathBuilder abortar sem gerar nada
            return s;
        }

        public static void ApplyCustomSeed(object gameLogicInstance)
        {
            Cache();
            if (gameLogicInstance == null || !MeowgicProceduralPlugin.UseCustomSeed.Value) return;
            object nv = _fSeedVar != null ? _fSeedVar.GetValue(gameLogicInstance) : null;
            if (nv == null) return;
            int s = EffectiveSeed();
            var m = nv.GetType().GetMethod("SetValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            m?.Invoke(nv, new object[] { s });
            MeowgicProceduralPlugin.Log.LogInfo("[Procedural] seed customizada aplicada: " + s +
                " (level " + CallStaticInt(_mGetLevel) + ") - replicada p/ todos os clientes.");
        }

        // pede um novo sorteio ao servidor (no host aplica a seed custom; no cliente
        // quem executa _NewSeedServer e o servidor, que usa a config dele)
        public static void RequestSeedNow()
        {
            Cache();
            try { _mSetNewSeed?.Invoke(null, null); } catch { }
        }

        // ---- parametros do builder ----------------------------------------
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

        static int ArrLen(FieldInfo f, object inst)
        {
            try { var a = f != null ? f.GetValue(inst) as Array : null; return a != null ? a.Length : 0; }
            catch { return 0; }
        }

        // Paths NAO sao filhos do builder na hierarquia (templates em roots
        // separados do prefab): coletar pelas referencias dos arrays do builder
        // (sequence[].path, start, paths, end) - sao essas que o Build usa.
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

        // Captura os originais na PRIMEIRA chamada (prefixo roda antes dos
        // outros mods escalarem o mesmo builder). Reuso com objeto vivo nao
        // recaptura (mesmo padrao da torre).
        public static void CaptureBuilderOriginals(object builder)
        {
            Cache();
            var comp = builder as Component;
            if (comp == null) return;
            int bid = comp.GetInstanceID();
            object[] existing;
            Component stored;
            if (_builderOriginals.TryGetValue(bid, out existing)
                && _builderRefs.TryGetValue(bid, out stored) && stored != null)
                return;
            _builderOriginals[bid] = new object[]
            {
                GetInt(_fBLength, builder), GetInt(_fBMaxEnemies, builder),
                GetFloat(_fBEnemyDistance, builder), GetInt(_fBDecorCount, builder),
                GetInt(_fBTestSeed, builder)
            };
            _builderRefs[bid] = comp;
            var seq0 = _fBSequence != null ? _fBSequence.GetValue(builder) as Array : null;
            if (seq0 != null) _builderOriginalSequence[bid] = (Array)seq0.Clone();
        }

        public static void ApplyBuilderTweaks(object builder)
        {
            Cache();
            var comp = builder as Component;
            if (comp == null) return;
            try
            {
                int bid = comp.GetInstanceID();
                var notes = new List<string>();

                // originais (capturados no prefixo) -> restaura tudo e reaplica a config atual
                CaptureBuilderOriginals(builder);
                object[] orig;
                _builderOriginals.TryGetValue(bid, out orig);
                if (orig == null) return;
                SetField(_fBLength, builder, orig[0]);
                SetField(_fBMaxEnemies, builder, orig[1]);
                SetField(_fBEnemyDistance, builder, orig[2]);
                SetField(_fBDecorCount, builder, orig[3]);
                SetField(_fBTestSeed, builder, orig[4]);

                int testSeedOrig = (int)orig[4];
                if (testSeedOrig != 0 && MeowgicProceduralPlugin.UseCustomSeed.Value)
                {
                    // testSeed>0 TRAVA a aleatoriedade: o Build usa testSeed em vez da seed replicada
                    SetField(_fBTestSeed, builder, 0);
                    notes.Add("testSeed " + testSeedOrig + "->0 (seed da rede)");
                }

                int seqLen = ArrLen(_fBSequence, builder);
                bool seqMode = seqLen > 0;
                ApplySequence(builder, bid, notes);

                if (MeowgicProceduralPlugin.OverridePathCount.Value && !seqMode)
                {
                    SetField(_fBLength, builder, MeowgicProceduralPlugin.PathCount.Value);
                    notes.Add("Length=" + MeowgicProceduralPlugin.PathCount.Value);
                }
                if (MeowgicProceduralPlugin.OverrideMaxEnemies.Value)
                {
                    SetField(_fBMaxEnemies, builder, MeowgicProceduralPlugin.MaxEnemies.Value);
                    notes.Add("MaxEnemies=" + MeowgicProceduralPlugin.MaxEnemies.Value);
                }
                if (MeowgicProceduralPlugin.OverrideEnemyDistance.Value)
                {
                    SetField(_fBEnemyDistance, builder, MeowgicProceduralPlugin.EnemyDistance.Value);
                    notes.Add("EnemyDistance=" + MeowgicProceduralPlugin.EnemyDistance.Value.ToString("0"));
                }
                if (MeowgicProceduralPlugin.OverrideDecorCount.Value)
                {
                    SetField(_fBDecorCount, builder, MeowgicProceduralPlugin.DecorCount.Value);
                    notes.Add("decorCount=" + MeowgicProceduralPlugin.DecorCount.Value);
                }

                var paths = CollectPaths(builder);
                foreach (var path in paths) TweakPath(path);
                int tileCount = TweakTileWeights(paths);

                float lf = MeowgicProceduralPlugin.PathLengthFactor.Value;
                float ef = MeowgicProceduralPlugin.PathEnemiesFactor.Value;
                if (Math.Abs(lf - 1f) > 0.001f) notes.Add("lengthFactor=" + lf.ToString("0.00"));
                if (Math.Abs(ef - 1f) > 0.001f) notes.Add("pathEnemiesFactor=" + ef.ToString("0.00"));
                if (MeowgicProceduralPlugin.RandomEnemiesOnPaths.Value) notes.Add("randomEnemies=on");

                MeowgicProceduralPlugin.Log.LogInfo("[Procedural] level '" + comp.gameObject.name +
                    "': seed=" + CallStaticInt(_mGetSeed) + " testSeed=" + testSeedOrig +
                    " seq=" + seqLen + " start/paths/end=" + ArrLen(_fBStart, builder) + "/" +
                    ArrLen(_fBPathsArr, builder) + "/" + ArrLen(_fBEnd, builder) +
                    " pathsColetados=" + paths.Count + (tileCount > 0 ? " tilesRemix=" + tileCount : "") +
                    (notes.Count > 0 ? " | " + string.Join(", ", notes) : "") + ".");
            }
            catch (Exception ex)
            {
                MeowgicProceduralPlugin.Log.LogWarning("[Procedural] falha ao ajustar builder: " + ex.Message);
            }
        }

        // Embaralha (deterministico pela seed efetiva) e/ou trunca a sequencia.
        // A ordem padrao do prefab e fixa: entries com 1 path ou noRandom=true
        // nao variam nunca - e isso que travava a macro-aleatoriedade.
        static void ApplySequence(object builder, int bid, List<string> notes)
        {
            try
            {
                Array original;
                if (!_builderOriginalSequence.TryGetValue(bid, out original) || original == null || original.Length == 0) return;
                var effective = (Array)original.Clone();
                bool shuffle = MeowgicProceduralPlugin.ShuffleSequence.Value;
                bool keepEnds = MeowgicProceduralPlugin.ShuffleKeepEnds.Value;

                foreach (var entry in effective)
                {
                    if (entry == null) continue;
                    var fNoRandom = entry.GetType().GetField("noRandom", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (fNoRandom == null) continue;
                    bool origNoRandom;
                    if (!_seqOriginalNoRandom.TryGetValue(entry, out origNoRandom))
                    {
                        origNoRandom = (bool)fNoRandom.GetValue(entry);
                        _seqOriginalNoRandom[entry] = origNoRandom;
                    }
                    fNoRandom.SetValue(entry, shuffle ? false : origNoRandom);
                }

                if (shuffle && effective.Length >= 2)
                {
                    var rng = new System.Random(EffectiveSeed() * 31 + 7);
                    int lo = keepEnds && effective.Length > 2 ? 1 : 0;
                    int hi = keepEnds && effective.Length > 2 ? effective.Length - 1 : effective.Length;
                    for (int i = hi - 1; i > lo; i--)
                    {
                        int j = rng.Next(lo, i + 1);
                        object tmp = effective.GetValue(i);
                        effective.SetValue(effective.GetValue(j), i);
                        effective.SetValue(tmp, j);
                    }
                    notes.Add("sequencia embaralhada (seed " + EffectiveSeed() + ")");
                }

                if (MeowgicProceduralPlugin.OverridePathCount.Value
                    && MeowgicProceduralPlugin.PathCount.Value >= 1
                    && MeowgicProceduralPlugin.PathCount.Value < effective.Length)
                {
                    int want = MeowgicProceduralPlugin.PathCount.Value;
                    var picked = new List<object>();
                    bool ends = keepEnds && effective.Length >= 2 && want >= 2;
                    if (want == 1) picked.Add(effective.GetValue(0));
                    else
                    {
                        if (ends) picked.Add(effective.GetValue(0));
                        int startIdx = ends ? 1 : 0;
                        int middleAvail = effective.Length - (ends ? 2 : 0);
                        int middleTake = Mathf.Clamp(want - (ends ? 2 : 0), 0, middleAvail);
                        for (int i = 0; i < middleTake; i++) picked.Add(effective.GetValue(startIdx + i));
                        if (ends) picked.Add(effective.GetValue(effective.Length - 1));
                    }
                    var newArr = Array.CreateInstance(effective.GetType().GetElementType(), picked.Count);
                    for (int i = 0; i < picked.Count; i++) newArr.SetValue(picked[i], i);
                    effective = newArr;
                    notes.Add("sequencia truncada p/ " + want + " caminhos");
                }

                SetField(_fBSequence, builder, effective);
            }
            catch { }
        }

        static void TweakPath(Component path)
        {
            int pid = path.GetInstanceID();
            object[] porig;
            Component storedP;
            if (!_pathOriginals.TryGetValue(pid, out porig)
                || !_pathRefs.TryGetValue(pid, out storedP) || storedP == null)
            {
                porig = new object[]
                {
                    GetInt(_fPLengthMin, path), GetInt(_fPLengthMax, path),
                    GetInt(_fPMaxEnemies, path),
                    _fPRandomEnemies != null && (bool)_fPRandomEnemies.GetValue(path)
                };
                _pathOriginals[pid] = porig;
                _pathRefs[pid] = path;
            }
            SetField(_fPLengthMin, path, porig[0]);
            SetField(_fPLengthMax, path, porig[1]);
            SetField(_fPMaxEnemies, path, porig[2]);
            SetField(_fPRandomEnemies, path, porig[3]);

            float lf = MeowgicProceduralPlugin.PathLengthFactor.Value;
            if (Math.Abs(lf - 1f) > 0.001f)
            {
                int mn = (int)porig[0], mx = (int)porig[1];
                int nMn = mn > 0 ? Mathf.Max(1, Mathf.RoundToInt(mn * lf)) : mn;
                int nMx = mx > 0 ? Mathf.Max(nMn, Mathf.RoundToInt(mx * lf)) : mx;
                SetField(_fPLengthMin, path, nMn);
                SetField(_fPLengthMax, path, nMx);
            }
            float ef = MeowgicProceduralPlugin.PathEnemiesFactor.Value;
            if (Math.Abs(ef - 1f) > 0.001f)
                SetField(_fPMaxEnemies, path, Mathf.Max(0, Mathf.RoundToInt((int)porig[2] * ef)));
            if (MeowgicProceduralPlugin.RandomEnemiesOnPaths.Value)
                SetField(_fPRandomEnemies, path, true);
        }

        static int TweakTileWeights(List<Component> paths)
        {
            int n = 0;
            try
            {
                var seen = new HashSet<int>();
                var remixRng = MeowgicProceduralPlugin.RandomizeTileWeights.Value
                    ? new System.Random(EffectiveSeed() * 17 + 3) : null;
                foreach (var path in paths)
                {
                    var all = _fPAll != null ? _fPAll.GetValue(path) as Array : null;
                    if (all == null || _fTileChance == null) continue;
                    foreach (var t in all)
                    {
                        var tc = t as Component;
                        if (tc == null || !seen.Add(tc.GetInstanceID())) continue;
                        int origChance;
                        if (!_tileOriginalChance.TryGetValue(tc.GetInstanceID(), out origChance))
                        {
                            origChance = (int)_fTileChance.GetValue(t);
                            _tileOriginalChance[tc.GetInstanceID()] = origChance;
                        }
                        if (remixRng != null) { _fTileChance.SetValue(t, remixRng.Next(1, 5)); n++; }
                        else _fTileChance.SetValue(t, origChance);
                    }
                }
            }
            catch { }
            return n;
        }

        // ---- tick / HUD ------------------------------------------------------
        public static void Tick()
        {
            if (Time.frameCount == _lastTickFrame) return;
            _lastTickFrame = Time.frameCount;
            try { TickInner(); }
            catch (Exception ex) { MeowgicProceduralPlugin.Log.LogWarning("[Procedural] tick erro: " + ex.Message); }
        }

        static void TickInner()
        {
            Cache();
            if (MeowgicProceduralPlugin.KeyMenu.Value.IsDown()) ProceduralHudBehaviour.ToggleMenu = !ProceduralHudBehaviour.ToggleMenu;

            object p = null;
            try { p = _mActivePlayer != null ? _mActivePlayer.Invoke(null, null) : null; } catch { }
            bool changed = !ReferenceEquals(p, _localPlayer);
            _localPlayer = p;
            if (p != null && changed) AttachHud(p);

            if (Time.time >= _nextStatusRefresh)
            {
                _nextStatusRefresh = Time.time + 0.5f;
                StatusSeed = CallStaticInt(_mGetSeed).ToString();
                StatusLevel = CallStaticInt(_mGetLevel).ToString();
            }
            if (ConfigDirty)
            {
                ConfigDirty = false;
                try { MeowgicProceduralPlugin.PluginInstance.Config.Save(); } catch { }
            }
        }

        static void AttachHud(object player)
        {
            try
            {
                var comp = (Component)player;
                if (comp.GetComponent<ProceduralHudBehaviour>() == null)
                    comp.gameObject.AddComponent<ProceduralHudBehaviour>();
            }
            catch (Exception ex) { MeowgicProceduralPlugin.Log.LogWarning("[Procedural] falha ao anexar HUD: " + ex.Message); }
        }

        public static void ToggleRow(string label, ConfigEntry<bool> entry) { ProceduralGuiHelpers.ToggleRow(label, entry); }
        public static void SliderRow(string label, ConfigEntry<float> entry, float min, float max) { ProceduralGuiHelpers.SliderRow(label, entry, min, max); }
        public static void IntSliderRow(string label, ConfigEntry<int> entry, int min, int max)
        {
            GUILayout.Label(label + ": " + entry.Value);
            float v = GUILayout.HorizontalSlider(entry.Value, min, max, GUILayout.Height(24));
            int iv = Mathf.RoundToInt(v);
            if (iv != entry.Value) { entry.Value = iv; ConfigDirty = true; }
        }
    }

    // --------------------------------------------------------------- HUD (IMGUI)
    public class ProceduralHudBehaviour : MonoBehaviour
    {
        public static bool ToggleMenu;
        static Rect _menuRect = new Rect(140, 90, 450, 560);
        static Vector2 _scroll;
        static string _seedText;

        void OnGUI()
        {
            if (!MeowgicProceduralPlugin.Enabled.Value) return;
            int oldLabel = GUI.skin.label.fontSize;
            int oldButton = GUI.skin.button.fontSize;
            int oldToggle = GUI.skin.toggle.fontSize;
            int oldWindow = GUI.skin.window.fontSize;
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.019f), 14, 22);
            GUI.skin.label.fontSize = fs;
            GUI.skin.button.fontSize = fs;
            GUI.skin.toggle.fontSize = fs;
            GUI.skin.window.fontSize = fs + 1;
            try { if (ToggleMenu) DrawMenu(); }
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
            float w = Mathf.Clamp(Screen.width * 0.35f, 410f, 500f);
            float h = Mathf.Clamp(Screen.height * 0.85f, 520f, Screen.height - 24f);
            _menuRect.width = w; _menuRect.height = h;
            _menuRect.x = Mathf.Clamp(_menuRect.x, 8, Mathf.Max(8, Screen.width - w - 8));
            _menuRect.y = Mathf.Clamp(_menuRect.y, 8, Mathf.Max(8, Screen.height - h - 8));
            _menuRect = GUI.Window(993, _menuRect, DrawContent, "Gerador Procedural (F9)");
        }

        void DrawContent(int id)
        {
            if (_seedText == null) _seedText = MeowgicProceduralPlugin.CustomSeed.Value.ToString();
            _scroll = GUILayout.BeginScrollView(_scroll);

            GUILayout.Label("Seed atual no jogo: " + ProceduralRuntime.StatusSeed + "  |  Level: " + ProceduralRuntime.StatusLevel);
            GUILayout.Space(4);
            ProceduralRuntime.ToggleRow("Usar seed fixa (host, replicada)", MeowgicProceduralPlugin.UseCustomSeed);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed:", GUILayout.Width(52));
            _seedText = GUILayout.TextField(_seedText ?? "", GUILayout.Height(28));
            if (GUILayout.Button("Aplicar", GUILayout.Height(28)))
            {
                int v;
                if (int.TryParse(_seedText, out v))
                {
                    MeowgicProceduralPlugin.CustomSeed.Value = v == 0 ? 1 : v;
                    ProceduralRuntime.ConfigDirty = true;
                }
            }
            if (GUILayout.Button("Sortear", GUILayout.Height(28)))
            {
                int v = UnityEngine.Random.Range(1, 100000000);
                MeowgicProceduralPlugin.CustomSeed.Value = v;
                _seedText = v.ToString();
                ProceduralRuntime.ConfigDirty = true;
            }
            GUILayout.EndHorizontal();
            ProceduralRuntime.ToggleRow("Incrementar seed por level (+0 por level)", MeowgicProceduralPlugin.IncrementSeedPerLevel);
            if (GUILayout.Button("Aplicar seed agora ( proxima fase )", GUILayout.Height(30)))
                ProceduralRuntime.RequestSeedNow();
            GUILayout.Label("Seed efetiva calculada: " + ProceduralRuntime.EffectiveSeed() +
                " (vale a partir do proximo NewSeed/fase).");
            GUILayout.Space(8);

            GUILayout.Label("-- Parametros (proxima ativacao de level) --");
            ProceduralRuntime.ToggleRow("Forcar n. de caminhos (Length)", MeowgicProceduralPlugin.OverridePathCount);
            if (MeowgicProceduralPlugin.OverridePathCount.Value)
                ProceduralRuntime.IntSliderRow("Caminhos", MeowgicProceduralPlugin.PathCount, 1, 30);
            ProceduralRuntime.ToggleRow("Embaralhar sequencia de caminhos (pela seed)", MeowgicProceduralPlugin.ShuffleSequence);
            if (MeowgicProceduralPlugin.ShuffleSequence.Value)
                ProceduralRuntime.ToggleRow("Manter inicio/fim da sequencia", MeowgicProceduralPlugin.ShuffleKeepEnds);
            ProceduralRuntime.SliderRow("Fator comprimento caminhos", MeowgicProceduralPlugin.PathLengthFactor, 0.5f, 3f);
            ProceduralRuntime.SliderRow("Fator inimigos por caminho", MeowgicProceduralPlugin.PathEnemiesFactor, 0f, 3f);
            ProceduralRuntime.ToggleRow("Inimigos aleatorios nos caminhos", MeowgicProceduralPlugin.RandomEnemiesOnPaths);
            ProceduralRuntime.ToggleRow("Forcar MaxEnemies global", MeowgicProceduralPlugin.OverrideMaxEnemies);
            if (MeowgicProceduralPlugin.OverrideMaxEnemies.Value)
                ProceduralRuntime.IntSliderRow("MaxEnemies", MeowgicProceduralPlugin.MaxEnemies, 0, 60);
            ProceduralRuntime.ToggleRow("Forcar EnemyDistance", MeowgicProceduralPlugin.OverrideEnemyDistance);
            if (MeowgicProceduralPlugin.OverrideEnemyDistance.Value)
                ProceduralRuntime.SliderRow("EnemyDistance (m)", MeowgicProceduralPlugin.EnemyDistance, 5f, 150f);
            ProceduralRuntime.ToggleRow("Forcar decorCount", MeowgicProceduralPlugin.OverrideDecorCount);
            if (MeowgicProceduralPlugin.OverrideDecorCount.Value)
                ProceduralRuntime.IntSliderRow("DecorCount", MeowgicProceduralPlugin.DecorCount, 0, 400);
            GUILayout.Space(6);
            ProceduralRuntime.ToggleRow("Remix: pesos aleatorios dos tiles (1-4)", MeowgicProceduralPlugin.RandomizeTileWeights);
            GUILayout.Space(6);
            GUILayout.Label("Em coop: seed no host replica p/ todos. Os demais parametros NAO sao networked - todos os clientes precisam do mod com a mesma config.");
            GUILayout.Space(4);
            if (GUILayout.Button("Fechar (F9)", GUILayout.Height(30))) ToggleMenu = false;
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }
    }

    internal static class ProceduralGuiHelpers
    {
        public static void ToggleRow(string label, ConfigEntry<bool> entry)
        {
            bool v = GUILayout.Toggle(entry.Value, " " + label);
            if (v != entry.Value) { entry.Value = v; ProceduralRuntime.ConfigDirty = true; }
        }
        public static void SliderRow(string label, ConfigEntry<float> entry, float min, float max)
        {
            GUILayout.Label(label + ": " + entry.Value.ToString("0.00"));
            float v = GUILayout.HorizontalSlider(entry.Value, min, max, GUILayout.Height(24));
            if (Math.Abs(v - entry.Value) > 0.001f) { entry.Value = v; ProceduralRuntime.ConfigDirty = true; }
        }
    }
}
