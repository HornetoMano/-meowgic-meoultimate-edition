// MeowgicPergaminhos - pergaminhos perdidos pelo mundo do Meowgic
// (Steam AppID 4252290) com historias de MAGOS-GATOS que andaram por
// aquelas fases ANTES do jogador, inspiradas em O Senhor dos Aneis,
// As Cronicas de Narnia, Harry Potter, Warcraft e Warhammer Fantasy.
//
// Como funciona:
//   * Rolos de pergaminho brilhantes (prop local: cilindro + faixa vermelha
//     + luz quente, flutuando/rotando) nascem espalhados adiante do jogador
//     (RNG de distancia/angulo, snap no chao por raycast) - N por cena.
//   * Perto de um rolo, o botao Interagir (E no teclado / X no Xbox, via
//     RemapKeyboardKey.Key("KeyInteract") - o mod de joystick ja faz o X
//     contar como Interagir) o pega: o rolo e EQUIPADO (miniatura grudada
//     na camera, cant. inferior direito) e a janela de leitura abre.
//   * Fechar (Interagir/Esc) guarda o texto no diario (tecla J): releia
//     qualquer pergaminho coletado quando quiser. Leituras sao lembradas
//     entre sessoes (PlayerPrefs), com botao de apagar no diario.
//   * As 15 historias sao sorteadas sem repeticao (deck embaralhado com
//     RNG): alguma fase sempre esconde uma historia nova de quem passou
//     por la antes.
//
// Tudo e local de proposito (cliente): sao props visuais meus, nao itens
// de rede do jogo (InteractiveItemSN) - em coop cada cliente ve os seus
// pergaminhos e sua propria leitura, sem dessincronizar a partida.

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MeowgicPergaminhos
{
    [BepInPlugin(PluginGuid, "Meowgic - Pergaminhos Perdidos", PluginVersion)]
    public class MeowgicPergaminhosPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.local.meowgic.pergaminhos";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<int> ScrollsPerScene;
        internal static ConfigEntry<float> SpawnMinDist, SpawnMaxDist, InteractRadius;
        internal static ConfigEntry<KeyboardShortcut> KeyJournal;
        internal static ConfigEntry<bool> ShowHudHint;
        internal static ConfigEntry<bool> PersistRead;

        void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("Geral", "Enabled", true, "Liga/desliga o mod inteiro.");
            ScrollsPerScene = Config.Bind("Mundo", "ScrollsPerScene", 3,
                "Quantos pergaminhos ficam perdidos ao mesmo tempo em cada cena/fase.");
            SpawnMinDist = Config.Bind("Mundo", "SpawnMinDistanceMeters", 10f, "Distancia minima do jogador onde um pergaminho nasce.");
            SpawnMaxDist = Config.Bind("Mundo", "SpawnMaxDistanceMeters", 35f, "Distancia maxima do jogador onde um pergaminho nasce.");
            InteractRadius = Config.Bind("Mundo", "InteractRadiusMeters", 2.8f, "Raio (m) para pegar/ler o pergaminho com Interagir.");
            KeyJournal = Config.Bind("Interface", "JournalKey", new KeyboardShortcut(KeyCode.J),
                "Tecla que abre/fecha o diario de pergaminhos coletados.");
            ShowHudHint = Config.Bind("Interface", "ShowHudHint", true,
                "Mostra no canto a contagem de pergaminhos lidos e a dica do diario.");
            PersistRead = Config.Bind("Geral", "PersistReadProgress", true,
                "Lembra quais historias ja foram lidas entre sessoes (PlayerPrefs).");

            var harmony = new Harmony(PluginGuid);
            try
            {
                PergaminhosPatches.PatchAll(harmony);
                Log.LogInfo("[Pergaminhos] patch aplicado (ActiveUpdate).");
            }
            catch (Exception ex)
            {
                Log.LogError("[Pergaminhos] falha ao aplicar patch: " + ex);
            }
            Log.LogInfo("[Pergaminhos] carregado. Procure rolos brilhantes pelo caminho: Interagir (E/X) pega e le; J abre o diario.");
        }
    }

    // --------------------------------------------------------------- historias
    internal class StoryDef
    {
        public string Id, Universe, Title, Mage, Text;
        public StoryDef(string id, string universe, string title, string mage, string text)
        { Id = id; Universe = universe; Title = title; Mage = mage; Text = text; }
    }

    internal static class Stories
    {
        public static readonly StoryDef[] All = new StoryDef[]
        {
            // ------------------------------------------------ Senhor dos Aneis
            new StoryDef("lotr1", "Senhor dos Aneis", "O Mago Cinzento e o Dedal de Ouro",
                "Miau-dalf, o Cinzento",
                "Passei pelo Condado das Patinhas com um dedal de ouro no bolso do casaco e nove gatos pacatos me seguindo ate a cerca. O menor deles, um jardineiro de bigodes tristes, fez a pergunta que eu temia: 'Mestre, o dedal faz miar mais alto?' Faz. Faz miar como um trombone. O Anel dos Gatos nao da poder sobre a Terra-Media inteira, so sobre a dispensa - e quase soube o bastante.\n\nEnterrei metade do mapa numa caixa de sapatos perto da Montanha do Papelao e segui para a Terra Sombria alem do balao. Se o dedal um dia chiar no seu bolso, nao o use em voz alta perto de leite derramado. - Miau-dalf, ix."),

            new StoryDef("lotr2", "Senhor dos Aneis", "A Sociedade do Bigode",
                "Frodo Miau, Portador de Dedal",
                "Nove patas aceitaram a jornada: um mago cinzento, um arqueiro de ouvidos pontudos, um anao ranzinza com machado pequeno, dois jardineiros e quatro primos. Em Valfenda Felina, o Senhor das Almofadas nos avisou que o Olho nao dorme - so cochila ouvindo o ronronado das almofadas.\n\nAtravessamos as Minas do Porão Empilhado gritando 'nao passe daqui!' para a sombra de fogo, e a ponte caiu no lugar certo. Levo esta lembranca: o dedal chegou ao Monte do Papelao porque ninguem quis carregar sozinho. Ronronem juntos, pequenos.\n\n- F.M., jardineiro e portador"),

            new StoryDef("lotr3", "Senhor dos Aneis", "Carta queimada no lar de um hobbit-gato",
                "Bilbo Miau, aposentado",
                "Escrevi isto para quando alguem bater a minha porta pedindo a 'grande historia'. Eu nao tenho uma espada falante nem um dragao domado; tenho uma despensa trancada a sete chaves de peixe e um mapa comida pelas bordas pelos proprios netos ratinhos.\n\nSe o seu caminho cruzar colinas de cenoura e rios de leite morno, pare. Coma. Parte para com os outros. O ouro nao ronrona; o pao quente, sim. E quando o trem do rio partir sem voce, pegue o proximo barco - sempre ha um proximo.\n\n- B. Miau, Vila do Bolo"),

            // ------------------------------------------------ Narnia
            new StoryDef("narnia1", "As Cronicas de Narnia", "O poste da lampada acesa no meio da neve",
                "Miau Lúcia, a Primeira",
                "Entrei pelo guarda-roupa fugindo dos caes do vizinho e sai num bosque de neve onde um lampiao ardia sozinho, sem ninguem para acende-lo. Um fauno de cachecol me ofereceu Cha e me avisou da Feiticeira Branca: ela proibia o Natal e peles... de mentira, coitada, tinha medo de gatos de verdade.\n\nAslam ronronou pelas colinas e o gelo rachou como vidro fino. Aprendi que a neve derrete quando alguem te chama pelo nome certo. Se achar um lampiao aceso no meio do nada, nao fuja: pisa devagar, o chao lembra quem o pisou.\n\n- Lúcia, primeira filhote a atravessar"),

            new StoryDef("narnia2", "As Cronicas de Narnia", "O Leao que fez o mundo ronronando",
                "Aslam, o Sopro",
                "Antes das arvores, houve um sopro. Um ronronado que virou vale, rio e estrela. Eu nao criei os gatos por acidente: criei-os para caçarem o medo de quatro patas e dormirem sobre o que amam.\n\nMas cuidado, pequenos escribas: toda terra amada pode ser vendida por um anel amarelo e um punhado de doce. Narnia nao caiu por falta de espadas; caiu quando esqueceram de olhar pela janela do guarda-roupa.\n\nSe ouvirem um ronronado vindo de dentro de um movel, abram devagar. - A."),

            new StoryDef("narnia3", "As Cronicas de Narnia", "O jardim fechado e a ultima jujuba",
                "Tio André Miau, arrependido",
                "Fui o tio que nunca deveria ter saboreado a fruta. Narnia nasceu bonita demais para um gato ganancioso: colinas-verdes, lampioes acesos e um pomar proibido com cheiro de mel e problema. Digorio, meu sobrinho, trouxe a ultima maçã e a plantou onde devia.\n\nGuardei esta folha para lembrar: magia que nasce de cobiça sempre cheira a mofo. Magia que nasce de partilha cheira a pao quente. Escolham o cheiro.\n\n- A. Miau, proprietario arrependido"),

            // ------------------------------------------------ Harry Potter
            new StoryDef("hp1", "Harry Potter", "A carta que miava antes de abrir",
                "Miau Potente, o Garoto que Sobreviveu",
                "A carta da Escola de Magia Felina chegou cheirando a sardinha e papelaria. Dentro: uma plataforma segredo atras do poste de leite, '9 e 3/4', travas de trenó e um chapeu Seletor de Novel que cantava listas de compras. O diretor era um gato branco de barba comprida chamado Bigodumbus.\n\nNa primeira noite, um espelho mostrou meu reflexo usando uma coleira de ouro - todo mundo ve o que deseja. Eu vi a minha mae gata ronronando. Guardei a coleira imaginaria: ela me pesa ate hoje, mas do jeito certo.\n\n- Miau P., cicatriz em forma de W"),

            new StoryDef("hp2", "Harry Potter", "O diario que escrevia pedindo petisco",
                "Gina M. Weasel-Gato",
                "Achei um diario velho no vaso da sala comunal. Escrevi 'oi' e ele respondeu 'oi, traz sardinha'. O diario pertencia a Tom Riddle-Gato, gato elegante e terrivel, que guardava um basilisco de estimacao na Camara dos Ronrons - uma cobra enorme que só obedecia quem falava a lingua dos chiados.\n\nQueimei as paginas na lareira quando percebi que ele queria os ronronos dos outros alunos para se reconstruir. Escrevo isto para quem achar um diario que escreve sozinho: nao alimente paginas. Alimente gatos.\n\n- G., gemea de bigodes"),

            new StoryDef("hp3", "Harry Potter", "A Pedra Filosofal era um peixe dourado",
                "Tom Riddle... quero dizer, Professor Gatuno Snape-Miau",
                "O peixe dourado guardava o segredo: quem o comesse viveria para sempre - e todo gato sabe que viver para sempre e um tedio mortal quando o sol da manha termina as oito. Fluffy, o caozinho de tres focinhos da porta proibida, dormia ouvindo harpa; bastou cantarolar e ele roncou como um motor.\n\nEncontrei o garoto no espelho final, de patas no peixe. Ele escolheu o gato: fatiou o destino em dois e ficou com o ronronado. A Pedra virou sopa. Foi a melhor sopa da historia.\n\n- S.M."),

            // ------------------------------------------------ Warcraft
            new StoryDef("wc1", "Warcraft", "O xama que ouvia a terra ronronar",
                "Gato Xamã dos Quatro Ventos",
                "Os elementos nao sao uma lista de feitiços, filhote. Sao vizinhos barulhentos. O Vento quer brincar com o seu pano; a Terra quer que voce finque a pata e segure; o Fogo quer a sua sardinha; a Agua quer o seu banho - e odeia ser ignorado.\n\nErgui um totem de arranhador na planicie e falei com os espiritos dos peixes-ancestrais. Eles responderam em espiral, como sempre. Se a terra ronrona debaixo das suas patas, e porque ela gosta de voce. Nao a empurre com magia pesada.\n\n- G.X., da tribo do Bigode Partido"),

            new StoryDef("wc2", "Warcraft", "A paladina da luz da lanterna",
                "Irmã Miau da Luz Serena",
                "A Luz nao é um farol de porto, e um candeeiro de cozinha: fraquinha, teimosa, acesa por quem acorda cedo. Aprendi a curar com ela enquanto os exercitos brigavam por bandeiras - bandeiras nao ronronam, e a noite fica longa sem ronronado.\n\nO martelo que carrego era, na verdade, uma panela abencoada. Bate em mortos-vivos, em caes de guarda e em qualquer um que se recuse a dividir o miolo de pao. Luz, cravou no meu diario, rima com atiz-here: quem acende, comparece.\n\n- Irma M., paladina aposentada"),

            new StoryDef("wc3", "Warcraft", "O druida que era muitos gatos",
                "Malfuriao Pluma-Peluda",
                "Ser druida é ser muitos: gato para espreitar, coruja para ver de cima, foca para o rio, urso para quando a colmeia nao coopera. O erro dos jovens e trocarem de forma para fugir. Troquem para entender.\n\nA Arvore-Mae ardeu porque alguem a tratou como lenha e nao como casa. Plantei uma muda no bolso do casaco e ela cresceu ronronando. Se voce atravessar uma floresta onde as arvores sussurram o seu nome, responda educadamente e siga: a floresta lembra dos gentis.\n\n- M.P."),

            // ------------------------------------------------ Warhammer Fantasy
            new StoryDef("wfb1", "Warhammer Fantasy", "O mago de Altdorf e o culto do Rato Cinzento",
                "Inquisidor Miau von Schnurren",
                "No Imperio, um bruxo se confessa ou e caçado por caes farejadores de feitiço. Eu confessei - e ganhei um grimorio, um chapeu alto e uma ordem permanente: vigiar os esgotos, onde o Rato Cinzento de Treze Caudas tece planos com unhas de ferro.\n\nVi skavens de bigodes roidos arrastando canhões de pedra verde por tuneis que cheiravam a queijo podre e heresia. O Imperio e grande demais para um gato sozinho, mas um gato com lanterna e odio a injustica resolve metade do mapa.\n\n- M.v.S., ordens do Conde Eleitor"),

            new StoryDef("wfb2", "Warhammer Fantasy", "A elfa sombria e o caldeirão gelado",
                "Malekith-Miau, o Senhor dos Gatos Frios",
                "Naggaroth nao é terra: e mau humor com neve. Meu reino de patas geladas tinha dragoes negros com sininhos no pescoço e escravos que pediam, por favor, para serem mordidos um pouco menos. Recusei por educação: mordi so o necessario.\n\nDeixei um caldeirao de sopa de neve para quem cruzar o passo. Nao toque: esta guardado com um feitiço frio. Se o seu focinho gelar, volte para o sol e lembre-se de que ate a escuridao mais funda aceita uma sesta ao meio-dia.\n\n- M-M., Rei Bruxo aposentado"),

            new StoryDef("wfb3", "Warhammer Fantasy", "O engenheiro anão e a pistola a vapor de leite",
                "Bardin Bigode-de-Ferro, Engenheiro",
                "Os anões nao fazem magia: fazem coisas que funcionam. Minha pistola dispara leite fervido a pressao - aromatizada com runa, curta o suficiente para nao acordar a montanha. Goblins verdes detestam cafe da manha, aprendi na marra.\n\nKaraz-a-Karak ronrona nas profundezas quando as runas estao alinhadas e as tulhas cheias. Se acharem um parafuso de bigode no caminho, nao o coma: traga ao salao. Um bigode, um machado, nenhuma misericordia para quem rouba leite.\n\n- B.B.F."),
        };
    }

    // ------------------------------------------------------------------ patches
    internal static class PergaminhosPatches
    {
        public static void PatchAll(Harmony harmony)
        {
            var cpc = PergaminhosRuntime.FindType("ControllerPlayerCharacter");
            PergaminhosRuntime.CpcType = cpc;
            if (cpc == null) throw new Exception("ControllerPlayerCharacter nao encontrado");
            var active = AccessTools.Method(cpc, "ActiveUpdate");
            if (active != null) harmony.Patch(active, postfix: new HarmonyMethod(typeof(PergaminhosPatches), nameof(ActiveUpdatePostfix)));
        }

        static bool _inTick;
        public static void ActiveUpdatePostfix()
        {
            if (_inTick) return;
            if (!MeowgicPergaminhosPlugin.Enabled.Value) return;
            _inTick = true;
            try { PergaminhosRuntime.Tick(); }
            catch (Exception ex) { MeowgicPergaminhosPlugin.Log.LogWarning("[Pergaminhos] tick erro: " + ex.Message); }
            finally { _inTick = false; }
        }
    }

    // ------------------------------------------------------------------ runtime
    internal class ScrollProp
    {
        public GameObject Go;
        public StoryDef Story;
        public float BaseY, Phase;
    }

    internal enum GuiState { None, Reading, Journal }

    internal static class PergaminhosRuntime
    {
        public static Type CpcType;
        static MethodInfo _mActivePlayer;
        static FieldInfo _fPlayerCamera;
        static MethodInfo _mRemapKey;
        static bool _cached;

        static object _localPlayer;
        static int _lastTickFrame = -1;
        static float _clock;
        static string _sceneName = "";
        static readonly List<ScrollProp> _props = new List<ScrollProp>();
        static readonly List<StoryDef> _collected = new List<StoryDef>();
        static readonly HashSet<string> _readIds = new HashSet<string>();
        static bool _readLoaded;
        static readonly List<int> _deck = new List<int>();
        static float _nextSpawnCheck, _nextRemapRefresh;
        static KeyCode _interactKey = KeyCode.E;
        static Material _matParchment, _matRed, _matParchmentDark;
        static GameObject _equippedGo;

        public static GuiState State = GuiState.None;
        public static StoryDef CurrentStory;
        public static string HintText = "";
        public static string ToastText = "";
        public static float ToastUntil;
        public static int TotalStories { get { return Stories.All.Length; } }
        public static int ReadCount { get { return _readIds.Count; } }
        public static List<StoryDef> Collected { get { return _collected; } }
        static float _openedAt;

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
            var charBase = FindType("CharacterBase");
            if (charBase != null) _mActivePlayer = AccessTools.Method(charBase, "ActivePlayer");
            if (CpcType != null) _fPlayerCamera = AccessTools.Field(CpcType, "playerCamera");
            var remap = FindType("RemapKeyboardKey");
            if (remap != null) _mRemapKey = AccessTools.Method(remap, "Key", new[] { typeof(string), typeof(KeyCode) });
        }

        static void LoadRead()
        {
            if (_readLoaded) return;
            _readLoaded = true;
            if (!MeowgicPergaminhosPlugin.PersistRead.Value) return;
            try
            {
                foreach (var s in Stories.All)
                    if (PlayerPrefs.GetInt("meowgic.perg.read." + s.Id, 0) == 1) _readIds.Add(s.Id);
            }
            catch { }
        }

        static void MarkRead(StoryDef s)
        {
            _readIds.Add(s.Id);
            if (MeowgicPergaminhosPlugin.PersistRead.Value)
            {
                try { PlayerPrefs.SetInt("meowgic.perg.read." + s.Id, 1); PlayerPrefs.Save(); } catch { }
            }
        }

        public static void WipeProgress()
        {
            _readIds.Clear();
            _collected.Clear();
            try
            {
                foreach (var s in Stories.All) PlayerPrefs.DeleteKey("meowgic.perg.read." + s.Id);
                PlayerPrefs.Save();
            }
            catch { }
            ReshuffleDeck();
            Toast("Progresso de leitura apagado. Novos magos-gatos te esperam pelo caminho.", 5f);
        }

        static void Toast(string text, float seconds)
        {
            ToastText = text;
            ToastUntil = Time.time + seconds;
        }

        static void ReshuffleDeck()
        {
            _deck.Clear();
            for (int i = 0; i < Stories.All.Length; i++) _deck.Add(i);
            var rnd = new System.Random((int)(DateTime.UtcNow.Ticks ^ (_deck.Count * 7919L)));
            for (int i = _deck.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(0, i + 1);
                int tmp = _deck[i]; _deck[i] = _deck[j]; _deck[j] = tmp;
            }
        }

        static StoryDef DrawStory()
        {
            if (_deck.Count == 0) ReshuffleDeck();
            int idx = _deck[_deck.Count - 1];
            _deck.RemoveAt(_deck.Count - 1);
            return Stories.All[idx];
        }

        static object ActivePlayer()
        {
            try { return _mActivePlayer != null ? _mActivePlayer.Invoke(null, null) : null; }
            catch { return null; }
        }

        static Vector3 Pos(object comp)
        {
            return comp != null ? ((Component)comp).transform.position : Vector3.zero;
        }

        static KeyCode InteractKeyCode()
        {
            if (_mRemapKey != null && Time.time >= _nextRemapRefresh)
            {
                _nextRemapRefresh = Time.time + 1.5f;
                try
                {
                    var r = _mRemapKey.Invoke(null, new object[] { "KeyInteract", KeyCode.E });
                    if (r is KeyCode kc && kc != KeyCode.None) _interactKey = kc;
                }
                catch { }
            }
            return _interactKey;
        }

        static bool InteractPressed()
        {
            try { return UnityEngine.Input.GetKeyDown(InteractKeyCode()); } catch { return false; }
        }

        static bool EscapePressed()
        {
            try { return UnityEngine.Input.GetKeyDown(KeyCode.Escape); } catch { return false; }
        }

        // ------------------------------------------------------------ props
        static Material MatParchment()
        {
            if (_matParchment != null) return _matParchment;
            _matParchment = MakeMat(new Color(0.88f, 0.77f, 0.53f));
            return _matParchment;
        }

        static Material MatParchmentDark()
        {
            if (_matParchmentDark != null) return _matParchmentDark;
            _matParchmentDark = MakeMat(new Color(0.72f, 0.60f, 0.38f));
            return _matParchmentDark;
        }

        static Material MatRed()
        {
            if (_matRed != null) return _matRed;
            _matRed = MakeMat(new Color(0.58f, 0.13f, 0.13f));
            return _matRed;
        }

        static Material MakeMat(Color c)
        {
            try
            {
                var sh = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse");
                if (sh != null)
                {
                    var m = new Material(sh);
                    m.color = c;
                    return m;
                }
            }
            catch { }
            return null;
        }

        static GameObject BuildScrollVisual()
        {
            var root = new GameObject("Pergaminho");
            // rolo principal (cilindro deitado)
            var roll = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            roll.name = "Rolo";
            var rc = roll.GetComponent<Collider>();
            if (rc != null) UnityEngine.Object.Destroy(rc);
            roll.transform.SetParent(root.transform, false);
            roll.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            roll.transform.localScale = new Vector3(0.09f, 0.30f, 0.09f);
            var rm = roll.GetComponent<Renderer>();
            if (rm != null && MatParchment() != null) rm.sharedMaterial = MatParchment();
            // faixa vermelha no meio
            var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            band.name = "Faixa";
            var bc = band.GetComponent<Collider>();
            if (bc != null) UnityEngine.Object.Destroy(bc);
            band.transform.SetParent(root.transform, false);
            band.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            band.transform.localScale = new Vector3(0.105f, 0.055f, 0.105f);
            var bm = band.GetComponent<Renderer>();
            if (bm != null && MatRed() != null) bm.sharedMaterial = MatRed();
            // pontinhas dos enrolados
            foreach (float sx in new[] { -0.30f, 0.30f })
            {
                var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                cap.name = "Ponta";
                var cc = cap.GetComponent<Collider>();
                if (cc != null) UnityEngine.Object.Destroy(cc);
                cap.transform.SetParent(root.transform, false);
                cap.transform.localPosition = new Vector3(sx, 0f, 0f);
                cap.transform.localScale = new Vector3(0.055f, 0.055f, 0.055f);
                var cm = cap.GetComponent<Renderer>();
                if (cm != null && MatParchmentDark() != null) cm.sharedMaterial = MatParchmentDark();
            }
            return root;
        }

        static ScrollProp SpawnScroll(Vector3 playerPos, Vector3 playerFwd)
        {
            float minD = MeowgicPergaminhosPlugin.SpawnMinDist.Value;
            float maxD = Mathf.Max(minD, MeowgicPergaminhosPlugin.SpawnMaxDist.Value);
            float baseYaw = Mathf.Atan2(playerFwd.x, playerFwd.z) * Mathf.Rad2Deg;
            for (int i = 0; i < 10; i++)
            {
                float yaw = i < 7
                    ? baseYaw + UnityEngine.Random.Range(-75f, 75f)
                    : UnityEngine.Random.Range(0f, 360f);
                float d = minD + UnityEngine.Random.value * (maxD - minD);
                var dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                Vector3 cand = playerPos + dir * d;
                RaycastHit hit;
                if (!Physics.Raycast(cand + Vector3.up * 12f, Vector3.down, out hit, 30f)) continue;
                if (Vector3.Distance(hit.point, playerPos) < 6f) continue;
                var go = BuildScrollVisual();
                var lightGo = new GameObject("Brilho");
                lightGo.transform.SetParent(go.transform, false);
                var li = lightGo.AddComponent<Light>();
                li.type = LightType.Point;
                li.color = new Color(1f, 0.82f, 0.45f);
                li.intensity = 0.9f;
                li.range = 5f;
                li.shadows = LightShadows.None;
                Vector3 at = hit.point + Vector3.up * 0.95f;
                go.transform.position = at;
                go.transform.rotation = Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0);
                var prop = new ScrollProp { Go = go, Story = DrawStory(), BaseY = at.y, Phase = UnityEngine.Random.Range(0f, 6.28f) };
                _props.Add(prop);
                return prop;
            }
            return null;
        }

        static void ClearProps()
        {
            foreach (var p in _props)
                if (p.Go != null) UnityEngine.Object.Destroy(p.Go);
            _props.Clear();
        }

        static void Unequip()
        {
            if (_equippedGo != null) { UnityEngine.Object.Destroy(_equippedGo); _equippedGo = null; }
        }

        static void Equip(StoryDef story)
        {
            Unequip();
            try
            {
                Camera cam = null;
                if (_fPlayerCamera != null && _localPlayer != null)
                    cam = _fPlayerCamera.GetValue(_localPlayer) as Camera;
                var go = BuildScrollVisual();
                go.name = "PergaminhoEquipado";
                if (cam != null)
                {
                    go.transform.SetParent(cam.transform, false);
                    go.transform.localPosition = new Vector3(0.30f, -0.24f, 0.62f);
                    go.transform.localRotation = Quaternion.Euler(18f, -24f, 12f);
                }
                else if (_localPlayer != null)
                {
                    var t = ((Component)_localPlayer).transform;
                    go.transform.SetParent(t, false);
                    go.transform.localPosition = new Vector3(0.4f, 1.1f, 0.4f);
                    go.transform.localRotation = Quaternion.Euler(0, 40f, 0);
                }
                go.transform.localScale = new Vector3(0.55f, 0.55f, 0.55f);
                _equippedGo = go;
            }
            catch (Exception ex) { MeowgicPergaminhosPlugin.Log.LogWarning("[Pergaminhos] equipar falhou: " + ex.Message); }
        }

        public static void OpenReader(StoryDef story)
        {
            CurrentStory = story;
            State = GuiState.Reading;
            _openedAt = Time.time;
            Equip(story);
            if (!_collected.Contains(story)) _collected.Add(story);
            MarkRead(story);
        }

        public static void CloseReaderTo(GuiState next)
        {
            Unequip();
            CurrentStory = null;
            State = next;
        }

        static void Collect(ScrollProp prop)
        {
            var story = prop.Story;
            if (prop.Go != null) UnityEngine.Object.Destroy(prop.Go);
            _props.Remove(prop);
            OpenReader(story);
            Toast("Pergaminho equipado: \"" + story.Title + "\" (" + story.Universe + ")", 5f);
            MeowgicPergaminhosPlugin.Log.LogInfo("[Pergaminhos] coletado+equipado: '" + story.Title + "' (" + story.Universe + ") de " + story.Mage + ".");
        }

        // ------------------------------------------------------------ tick
        public static void Tick()
        {
            if (Time.frameCount == _lastTickFrame) return;
            _lastTickFrame = Time.frameCount;
            _clock += Time.deltaTime;
            HintText = "";
            try { TickInner(); }
            catch (Exception ex) { MeowgicPergaminhosPlugin.Log.LogWarning("[Pergaminhos] tick erro: " + ex.Message); }
        }

        static void TickInner()
        {
            Cache();
            LoadRead();

            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != _sceneName)
            {
                _sceneName = scene;
                ClearProps();
                Unequip();
                State = GuiState.None;
                CurrentStory = null;
                ReshuffleDeck();
                MeowgicPergaminhosPlugin.Log.LogInfo("[Pergaminhos] cena '" + scene + "': pergaminhos espalhados de novo.");
            }

            object p = ActivePlayer();
            if (!ReferenceEquals(p, _localPlayer))
            {
                _localPlayer = p;
                if (p != null) AttachHud(p);
            }
            if (_localPlayer == null) return;

            // animacao dos rolos no mundo (flutua + gira devagar)
            foreach (var prop in _props)
            {
                if (prop.Go == null) continue;
                var t = prop.Go.transform;
                t.position = new Vector3(t.position.x, prop.BaseY + Mathf.Sin(_clock * 1.4f + prop.Phase) * 0.14f, t.position.z);
                t.Rotate(0f, 24f * Time.deltaTime, 0f);
            }

            // teclas de janela
            bool journalDown = false;
            try { journalDown = MeowgicPergaminhosPlugin.KeyJournal.Value.IsDown(); } catch { }
            if (journalDown)
            {
                if (State == GuiState.Journal) CloseReaderTo(GuiState.None);
                else { Unequip(); State = GuiState.Journal; }
            }
            else if (EscapePressed() && State != GuiState.None)
            {
                CloseReaderTo(GuiState.None);
            }

            if (State == GuiState.Reading)
            {
                if (InteractPressed() && Time.time - _openedAt > 0.3f)
                    CloseReaderTo(GuiState.None);
                return;
            }
            if (State == GuiState.Journal) return;

            // mantem N pergaminhos perdidos por perto
            if (Time.time >= _nextSpawnCheck)
            {
                _nextSpawnCheck = Time.time + 0.6f;
                int want = Mathf.Max(0, MeowgicPergaminhosPlugin.ScrollsPerScene.Value);
                if (_props.Count < want)
                {
                    Vector3 pp = Pos(_localPlayer);
                    Vector3 fwd = ((Component)_localPlayer).transform.forward; fwd.y = 0;
                    if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                    var made = SpawnScroll(pp, fwd.normalized);
                    if (made != null)
                        MeowgicPergaminhosPlugin.Log.LogInfo("[Pergaminhos] rolo perdido criado " +
                            Mathf.RoundToInt(Vector3.Distance(pp, made.Go.transform.position)) + "m adiante ('" + made.Story.Title + "').");
                }
            }

            // perto de um rolo? dica + coleta com Interagir
            Vector3 myPos = Pos(_localPlayer);
            ScrollProp nearest = null; float best = float.MaxValue;
            foreach (var prop in _props)
            {
                if (prop.Go == null) continue;
                float d = Vector3.Distance(myPos, prop.Go.transform.position);
                if (d < best) { best = d; nearest = prop; }
            }
            if (nearest != null && best <= MeowgicPergaminhosPlugin.InteractRadius.Value)
            {
                HintText = "Interagir (E / X): pegar o pergaminho";
                if (InteractPressed()) Collect(nearest);
            }
        }

        static void AttachHud(object player)
        {
            try
            {
                var comp = (Component)player;
                if (comp.GetComponent<PergaminhosHudBehaviour>() == null)
                    comp.gameObject.AddComponent<PergaminhosHudBehaviour>();
            }
            catch { }
        }
    }

    // HUD/leitor/diario grudados no jogador (mesmo padrao dos outros mods).
    public class PergaminhosHudBehaviour : MonoBehaviour
    {
        static Rect _readerRect = new Rect(0, 0, 680, 520);
        static Rect _journalRect = new Rect(0, 0, 560, 520);
        static Vector2 _readerScroll, _journalScroll;

        void OnGUI()
        {
            if (!MeowgicPergaminhosPlugin.Enabled.Value) return;
            int oldLabel = GUI.skin.label.fontSize;
            int oldButton = GUI.skin.button.fontSize;
            int oldWindow = GUI.skin.window.fontSize;
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.021f), 13, 23);
            GUI.skin.label.fontSize = fs;
            GUI.skin.button.fontSize = fs;
            GUI.skin.window.fontSize = fs + 1;
            var oldBg = GUI.backgroundColor;
            try
            {
                if (PergaminhosRuntime.State == GuiState.None)
                {
                    if (!string.IsNullOrEmpty(PergaminhosRuntime.HintText))
                    {
                        // esquerda, fora da barra de mana (baixo-centro)
                        var r = new Rect(10, Screen.height * 0.56f, 450, 34);
                        GUI.Box(r, PergaminhosRuntime.HintText);
                    }
                    else if (MeowgicPergaminhosPlugin.ShowHudHint.Value)
                    {
                        string keyName = "J";
                        try { keyName = MeowgicPergaminhosPlugin.KeyJournal.Value.ToString(); } catch { }
                        if (keyName.Contains("KeyCode.")) keyName = keyName.Replace("KeyCode.", "");
                        var r = new Rect(Screen.width - 320, Screen.height - 42, 310, 32);
                        GUI.Box(r, keyName + ": diario  •  lidos " + PergaminhosRuntime.ReadCount + "/" + PergaminhosRuntime.TotalStories);
                    }
                }
                string t = PergaminhosRuntime.ToastText;
                if (!string.IsNullOrEmpty(t) && Time.time <= PergaminhosRuntime.ToastUntil)
                {
                    // esquerda tambem (a barra de mana ocupa o baixo-centro)
                    var tr = new Rect(10, Screen.height * 0.56f + 40, 560, 36);
                    GUI.Box(tr, t);
                }
                if (PergaminhosRuntime.State == GuiState.Reading && PergaminhosRuntime.CurrentStory != null) DrawReader();
                else if (PergaminhosRuntime.State == GuiState.Journal) DrawJournal();
            }
            finally
            {
                GUI.skin.label.fontSize = oldLabel;
                GUI.skin.button.fontSize = oldButton;
                GUI.skin.window.fontSize = oldWindow;
                GUI.backgroundColor = oldBg;
            }
        }

        void DrawReader()
        {
            var s = PergaminhosRuntime.CurrentStory;
            float w = Mathf.Clamp(Screen.width * 0.62f, 420f, 720f);
            float h = Mathf.Clamp(Screen.height * 0.78f, 360f, 560f);
            _readerRect.width = w; _readerRect.height = h;
            _readerRect.x = Mathf.Clamp((Screen.width - w) / 2f, 8, Mathf.Max(8, Screen.width - w - 8));
            _readerRect.y = Mathf.Clamp((Screen.height - h) / 2f, 8, Mathf.Max(8, Screen.height - h - 8));
            GUI.backgroundColor = new Color(0.93f, 0.86f, 0.64f, 1f); // pergaminho
            _readerRect = GUI.Window(977, _readerRect, id =>
            {
                var dark = new GUIStyle(GUI.skin.label) { wordWrap = true };
                dark.normal.textColor = new Color(0.16f, 0.10f, 0.04f);
                var center = new GUIStyle(dark) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                var sub = new GUIStyle(dark) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Italic };
                GUILayout.Label(s.Universe.ToUpperInvariant(), sub);
                GUILayout.Label(s.Title, center);
                GUILayout.Label("escrito por " + s.Mage + ", um mago-gato que andou por estas fases antes de voce", sub);
                GUILayout.Box("", GUILayout.Height(2));
                _readerScroll = GUILayout.BeginScrollView(_readerScroll);
                GUILayout.Label(s.Text, dark);
                GUILayout.EndScrollView();
                GUILayout.Space(6);
                if (GUILayout.Button("Fechar (Interagir / Esc)", GUILayout.Height(34)))
                    PergaminhosRuntime.CloseReaderTo(GuiState.None);
                GUI.DragWindow(new Rect(0, 0, 10000, 22));
            }, "Pergaminho");
            GUI.backgroundColor = new Color(1f, 1f, 1f, 1f);
        }

        void DrawJournal()
        {
            float w = Mathf.Clamp(Screen.width * 0.5f, 400f, 620f);
            float h = Mathf.Clamp(Screen.height * 0.78f, 360f, 560f);
            _journalRect.width = w; _journalRect.height = h;
            _journalRect.x = Mathf.Clamp((Screen.width - w) / 2f, 8, Mathf.Max(8, Screen.width - w - 8));
            _journalRect.y = Mathf.Clamp((Screen.height - h) / 2f, 8, Mathf.Max(8, Screen.height - h - 8));
            GUI.backgroundColor = new Color(0.90f, 0.82f, 0.60f, 1f);
            _journalRect = GUI.Window(978, _journalRect, id =>
            {
                var dark = new GUIStyle(GUI.skin.label) { wordWrap = true };
                dark.normal.textColor = new Color(0.16f, 0.10f, 0.04f);
                GUILayout.Label("Pergaminhos perdidos coletados: " + PergaminhosRuntime.Collected.Count +
                    "  •  historias ja lidas: " + PergaminhosRuntime.ReadCount + "/" + PergaminhosRuntime.TotalStories, dark);
                _journalScroll = GUILayout.BeginScrollView(_journalScroll);
                if (PergaminhosRuntime.Collected.Count == 0)
                {
                    GUILayout.Label("Nenhum pergaminho coletado ainda. Procure rolos brilhando e flutuando pelo caminho - outros magos-gatos deixaram historias neles.", dark);
                }
                else
                {
                    foreach (var s in PergaminhosRuntime.Collected)
                    {
                        string label = "[" + s.Universe + "] " + s.Title + "  —  " + s.Mage;
                        if (GUILayout.Button(label, GUILayout.Height(36)))
                            PergaminhosRuntime.OpenReader(s);
                    }
                }
                GUILayout.EndScrollView();
                GUILayout.Space(6);
                if (GUILayout.Button("Fechar diario", GUILayout.Height(32)))
                    PergaminhosRuntime.CloseReaderTo(GuiState.None);
                if (GUILayout.Button("Apagar progresso de leitura salvo", GUILayout.Height(28)))
                    PergaminhosRuntime.WipeProgress();
                GUI.DragWindow(new Rect(0, 0, 10000, 22));
            }, "Diario de Pergaminhos");
            GUI.backgroundColor = new Color(1f, 1f, 1f, 1f);
        }
    }
}
