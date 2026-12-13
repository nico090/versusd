using System.Collections.Generic;
using System.Text;
using Mirror;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameState;
using TMPro;
using VersusD.Gameplay.UI.Style;
using UnityEngine;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// Client-side in-game HUD for the PvPvE deathmatch: countdown timer (with the x2 marker during
    /// the final phase), live scoreboard, phase announcements and kill feed.
    /// Self-builds its Canvas UI when serialized refs are not wired.
    /// Discovers NetworkGameState at runtime and subscribes to its SyncVar/SyncList callbacks.
    /// </summary>
    public class DeathmatchHUD : MonoBehaviour
    {
        /// <summary>
        /// La HUD se engancha sola al arranque del estado de partida en el cliente.
        /// </summary>
        /// <remarks>
        /// Antes era <c>NetworkGameState</c> el que llamaba a <see cref="EnsureInstance"/>. Se
        /// invirtio para que el gameplay no dependa del assembly de UI. El <c>-=</c> antes del
        /// <c>+=</c> es por el domain reload del Editor, que reinicia los estaticos pero no
        /// siempre en el orden que uno espera.
        /// </remarks>
        public static void Install()
        {
            NetworkGameState.ClientStarted -= EnsureInstance;
            NetworkGameState.ClientStarted += EnsureInstance;
        }

        public static void EnsureInstance()
        {
            if (FindAnyObjectByType<DeathmatchHUD>() == null)
                new GameObject("DeathmatchHUD").AddComponent<DeathmatchHUD>();
        }

        TextMeshProUGUI m_TimerText;

        /// <summary>
        /// The word under the clock while the warm-up runs. The countdown up there is standing in
        /// for the match clock, and a green number on its own does not say which of the two it is;
        /// this does, for anyone who joined after the banner had already come and gone.
        /// </summary>
        TextMeshProUGUI m_TimerLabel;
        TextMeshProUGUI m_ScoreboardText;
        TextMeshProUGUI m_AnnouncementText;

        /// <summary>El rotulo rojo del marcador de arriba: el modo, o CALENTAMIENTO.</summary>
        Image m_ModeTag;

        /// <summary>Futbol: los dos equipos a los costados del reloj, cada uno con su color y sus goles.</summary>
        Image m_TeamPlateA, m_TeamPlateB;
        TextMeshProUGUI m_TeamTextA, m_TeamTextB;
        string m_TeamSignature;

        /// <summary>La placa inclinada detras del anuncio; toma su color.</summary>
        Image m_AnnouncementPlate;

        /// <summary>Las filas del feed, cada una en su placa oscura, de arriba para abajo.</summary>
        readonly List<(Image plate, TextMeshProUGUI text)> m_FeedRows = new List<(Image, TextMeshProUGUI)>();

        NetworkGameState m_NetworkGameState;

        /// <summary>
        /// Locally ticked copy of the countdown. The server only publishes the timer once a second
        /// (see NetworkGameState.Update), so without this the display would visibly stutter; each
        /// sync snaps it back to the authoritative value.
        /// </summary>
        float m_DisplayedTime;

        /// <summary>Locally ticked copy of the warm-up clock, for the same reason as
        /// <see cref="m_DisplayedTime"/> — the server only publishes it once a second.</summary>
        float m_DisplayedWarmup;

        /// <summary>
        /// Clearance kept at the top right for the pause button. Everything this HUD draws in that
        /// corner starts below it, which is what stops the scoreboard and the corner icon from
        /// sharing pixels the way the scoreboard and the sample's gear used to.
        /// </summary>
        const float k_TopRightGutter = 92f;

        const float k_AnnouncementSeconds = 3.5f;
        const float k_KillFeedSeconds = 4f;
        const int k_KillFeedMaxLines = 4;

        float m_AnnouncementHideAt;

        readonly List<(string text, float expiresAt)> m_KillFeed = new List<(string, float)>();

        /// <summary>Racha de cada jugador en el feed: cuantas bajas seguidas y cuando fue la ultima.</summary>
        readonly Dictionary<string, (int count, float at)> m_Streaks = new Dictionary<string, (int, float)>();

        /// <summary>
        /// Semilla del relato. Arranca al azar y avanza con cada frase, asi dos bajas seguidas no
        /// se relatan igual. Es solo texto local: no hace falta que coincida entre clientes.
        /// </summary>
        int m_RelatoSeed;

        static readonly Color k_DoubleKillsColor = HudSkin.Gold; // the x2 marker is a reward

        /// <summary>Extraccion: el azul de las luces del patrullero, para "cae la cana".</summary>
        static readonly Color k_PoliceColor = new Color(0.36f, 0.56f, 1f, 1f);

        /// <summary>El titulo del marcador, que cambia con el modo.</summary>
        TextMeshProUGUI m_ScoreboardHeader;

        /// <summary>
        /// Warm-up countdown: violet, so it can't be mistaken for the match clock (blue) or for
        /// its last thirty seconds (red). Was green, which was the only green left in the game.
        /// </summary>
        static readonly Color k_WarmupColor = HudSkin.AccentViolet;

        /// <summary>
        /// Rank colours for the first three places: gold, silver, bronze. Standings are the one
        /// thing a player reads mid-fight, and a colour is read faster than a number.
        /// </summary>
        static readonly string[] k_RankColors = { "FFD34D", "D8E0EA", "E39A5A" };

        /// <summary>The row belonging to this client, in the HUD accent.</summary>
        const string k_LocalRowColor = "7FE0FF";

        void Start()
        {
            // En Start y no en el inicializador: Unity no deja usar Random en el constructor.
            m_RelatoSeed = UnityEngine.Random.Range(0, int.MaxValue);
            TryFindAndSubscribe();
        }

        void Update()
        {
            if (m_NetworkGameState == null)
            {
                TryFindAndSubscribe();
                return;
            }

            TickLocalTimer();
            RefreshTeams();
            ExpireAnnouncement();
            ExpireKillFeed();
        }

        void TryFindAndSubscribe()
        {
            m_NetworkGameState = Object.FindAnyObjectByType<NetworkGameState>();
            if (m_NetworkGameState == null) return;

            EnsureUI();
            m_NetworkGameState.OnTimeRemainingChangedEvent += OnTimerChanged;
            m_NetworkGameState.OnWarmupRemainingChangedEvent += OnWarmupChanged;
            m_NetworkGameState.OnPhaseChangedEvent += OnPhaseChanged;
            m_NetworkGameState.OnPhaseAnnouncedEvent += OnPhaseAnnounced;
            m_NetworkGameState.OnKillFeedEvent += OnKill;
            m_NetworkGameState.OnRaidFeedEvent += OnRaidFeed;
            m_NetworkGameState.OnGoalEvent += OnGoal;
            m_NetworkGameState.OnTeamGoalEvent += OnTeamGoal;
            m_NetworkGameState.Scores.Callback += OnScoresChanged;

            m_DisplayedTime = m_NetworkGameState.TimeRemaining;
            m_DisplayedWarmup = m_NetworkGameState.WarmupRemaining;
            RefreshTimer();
            RefreshScoreboard();
        }

        void OnDestroy()
        {
            if (m_NetworkGameState == null) return;
            m_NetworkGameState.OnTimeRemainingChangedEvent -= OnTimerChanged;
            m_NetworkGameState.OnWarmupRemainingChangedEvent -= OnWarmupChanged;
            m_NetworkGameState.OnPhaseChangedEvent -= OnPhaseChanged;
            m_NetworkGameState.OnPhaseAnnouncedEvent -= OnPhaseAnnounced;
            m_NetworkGameState.OnKillFeedEvent -= OnKill;
            m_NetworkGameState.OnRaidFeedEvent -= OnRaidFeed;
            m_NetworkGameState.OnGoalEvent -= OnGoal;
            m_NetworkGameState.OnTeamGoalEvent -= OnTeamGoal;
            m_NetworkGameState.Scores.Callback -= OnScoresChanged;
        }

        void OnTimerChanged(float _, float newVal)
        {
            m_DisplayedTime = newVal;
            RefreshTimer();
        }

        void OnWarmupChanged(float _, float newVal)
        {
            m_DisplayedWarmup = newVal;
            RefreshTimer();
        }

        void OnPhaseChanged(MatchPhase _, MatchPhase __) => RefreshTimer();

        void OnScoresChanged(SyncList<ScoreEntry>.Operation op, int index, ScoreEntry old, ScoreEntry @new)
            => RefreshScoreboard();

        void TickLocalTimer()
        {
            if (m_NetworkGameState.Phase == MatchPhase.Warmup)
            {
                if (m_DisplayedWarmup > 0f)
                {
                    m_DisplayedWarmup = Mathf.Max(0f, m_DisplayedWarmup - Time.deltaTime);
                    RefreshTimer();
                }

                return;
            }

            if (m_NetworkGameState.Phase != MatchPhase.Normal && m_NetworkGameState.Phase != MatchPhase.DoubleKills)
            {
                return;
            }

            if (m_DisplayedTime <= 0f) return;

            m_DisplayedTime = Mathf.Max(0f, m_DisplayedTime - Time.deltaTime);
            RefreshTimer();
        }

        void RefreshTimer()
        {
            if (m_TimerText == null || m_NetworkGameState == null) return;

            // The match clock stands still at its full length through the warm-up, so showing it
            // would be a number that never moves. The warm-up's own countdown goes in its place,
            // which is also what tells a player who missed the banner why nothing is happening yet.
            if (m_NetworkGameState.Phase == MatchPhase.Warmup)
            {
                int warmupSecs = Mathf.CeilToInt(m_DisplayedWarmup);
                // Same mm:ss shape as the match clock it stands in for, so it reads as a clock
                // rather than as a stray number.
                m_TimerText.text = $"{warmupSecs / 60}:{warmupSecs % 60:D2}";
                m_TimerText.color = UIColors.Crema;
                ShowTimerLabel(true);
                return;
            }

            ShowTimerLabel(false);

            float seconds = m_NetworkGameState.Phase == MatchPhase.Ended ? 0f : m_DisplayedTime;
            int mins = Mathf.FloorToInt(seconds / 60f);
            int secs = Mathf.FloorToInt(seconds % 60f);

            bool doubleKills = m_NetworkGameState.Phase == MatchPhase.DoubleKills;
            bool extraction = m_NetworkGameState.IsExtraction;

            // En extraccion el tramo final no duplica nada: es cuando cae la cana.
            string marker = extraction ? "  CANA" : "  x2";
            m_TimerText.text = doubleKills ? $"{mins}:{secs:D2}{marker}" : $"{mins}:{secs:D2}";

            m_TimerText.color = doubleKills
                ? (extraction ? k_PoliceColor : k_DoubleKillsColor)
                : (seconds <= 30f ? UIColors.RojoFilete : UIColors.Crema);
        }

        /// <summary>
        /// Turns the warm-up caption under the clock on or off. Toggled by object rather than by
        /// blanking the string so it takes no layout space once the match is running.
        /// </summary>
        void ShowTimerLabel(bool show)
        {
            if (m_TimerLabel == null || m_ModeTag == null) return;

            // Transmision: el rotulo del marcador dice el modo, y en el calentamiento lo dice a el.
            string text = show ? "CALENTAMIENTO" : IsExtraction ? "EXTRACCIÓN" : IsFootball ? "FÚTBOL" : "TODOS CONTRA TODOS";
            if (m_TimerLabel.text != text) m_TimerLabel.text = text;
            var color = show ? k_WarmupColor : UIColors.RojoFilete;
            m_ModeTag.color = color;
            m_TimerLabel.color = TvGraphics.InkFor(color);
        }

        // ---------------------------------------------------------------- announcements

        void OnPhaseAnnounced(MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.Warmup:
                    ShowAnnouncement("CALENTAMIENTO", k_WarmupColor);
                    break;
                case MatchPhase.Normal:
                    // Only ever announced coming out of the warm-up: Normal is the phase the match
                    // starts in, and SetPhase is the only thing that fires this.
                    ShowAnnouncement(Relato.Pick(IsExtraction ? Relato.ArranqueExtraccion
                        : IsFootball ? Relato.ArranqueFutbol : Relato.ArranqueTodosContraTodos, m_RelatoSeed++), Color.white);
                    break;
                case MatchPhase.DoubleKills:
                    if (IsExtraction)
                        ShowAnnouncement("¡CAE LA CANA!", k_PoliceColor);
                    else if (IsFootball)
                        ShowAnnouncement("¡GOLES DOBLES!", k_DoubleKillsColor);
                    else
                        ShowAnnouncement("¡BAJAS DOBLES!", k_DoubleKillsColor);
                    break;
                case MatchPhase.Ended:
                    ShowAnnouncement(Relato.Pick(IsExtraction ? Relato.FinalExtraccion
                        : IsFootball ? Relato.FinalFutbol : Relato.FinalTodosContraTodos, m_RelatoSeed++), Color.white);
                    break;
            }
        }

        void ShowAnnouncement(string text, Color color)
        {
            if (m_AnnouncementText == null) return;
            // Transmision: el anuncio es una placa inclinada del color del momento; el blanco de
            // "empieza" va en verde cancha.
            var plate = color == Color.white ? UIColors.VerdeCancha : color;
            m_AnnouncementText.text = text;
            m_AnnouncementText.color = TvGraphics.InkFor(plate);
            m_AnnouncementPlate.color = plate;
            m_AnnouncementPlate.gameObject.SetActive(true);
            m_AnnouncementHideAt = Time.time + k_AnnouncementSeconds;
        }

        void ExpireAnnouncement()
        {
            if (m_AnnouncementText == null) return;
            if (m_AnnouncementHideAt > 0f && Time.time >= m_AnnouncementHideAt)
            {
                m_AnnouncementText.text = string.Empty;
                m_AnnouncementPlate.gameObject.SetActive(false);
                m_AnnouncementHideAt = 0f;
            }
        }

        // ------------------------------------------------------------------- kill feed

        bool IsExtraction => m_NetworkGameState != null && m_NetworkGameState.IsExtraction;
        bool IsFootball => m_NetworkGameState != null && m_NetworkGameState.IsFootball;

        void OnKill(string killerName, string victimName, int points)
        {
            // En extraccion matar no da puntos: un "(+0)" en cada linea seria ruido.
            // Los enemigos llegan con su nombre del asset ("Imp"): se muestran como del cuerpo
            // arbitral. Un jugador no esta en la tabla y queda como es.
            string rawKiller = killerName, rawVictim = victimName;
            killerName = FootballNames.Name(killerName);
            victimName = FootballNames.Name(victimName);
            string line = Relato.Baja(killerName, victimName, m_RelatoSeed++);
            AddFeedLine(points > 0 ? $"{line}  (+{points})" : line);

            // La racha solo cuenta jugador contra jugador: un nombre que la tabla traduce es un NPC.
            bool playerVsPlayer = killerName == rawKiller && victimName == rawVictim;
            if (playerVsPlayer && !string.IsNullOrEmpty(killerName)) AnnounceStreak(killerName);
        }

        /// <summary>Doblete, triplete...: el aviso grande cuando alguien baja a varios seguidos.</summary>
        void AnnounceStreak(string killer)
        {
            float now = Time.time;
            m_Streaks.TryGetValue(killer, out var previous);
            int count = Relato.SiguienteRacha(previous.count, previous.at, now);
            m_Streaks[killer] = (count, now);

            string shout = Relato.Racha(killer, count);
            if (shout != null) ShowAnnouncement(shout, k_DoubleKillsColor);
        }

        /// <summary>Extraccion: alguien salio, levanto el trapo, cayo la cana.</summary>
        void OnRaidFeed(string line) => AddFeedLine($"<color=#F9D652>{line}</color>");

        /// <summary>
        /// Un gol: el grito arriba al medio, con tantas O como entren, y la linea en el feed.
        /// </summary>
        void OnGoal(string scorer, int reward, bool cash)
        {
            ShowAnnouncement(Relato.Grito(m_RelatoSeed++), HudSkin.Amethyst);
            string prize = cash ? $"+{ExtractionRules.FormatMoney(reward)} encima" : $"+{reward}";
            AddFeedLine($"<color=#F9D652>¡Gol de {scorer}!</color>  ({prize})");
        }

        /// <summary>Gol por equipos: el grito en el color del equipo, y quien la metio en el feed.</summary>
        void OnTeamGoal(byte team, string scorer, bool ownGoal)
        {
            var barra = ClubColors.At(m_NetworkGameState.ClubOfTeam(team));
            ShowAnnouncement($"¡GOOOOL DE {barra.Name.ToUpperInvariant()}!", barra.Primary);
            string hex = ClubColors.ToHex(ClubColors.ReadableOnDark(barra));
            string line = string.IsNullOrEmpty(scorer)
                ? $"<color=#{hex}>Gol de {barra.Name}</color>"
                : ownGoal
                    ? $"<color=#{hex}>Gol de {barra.Name}</color>  (en contra de {scorer})"
                    : $"<color=#{hex}>¡Gol de {scorer}!</color>";
            AddFeedLine(line);
            RefreshTeams();
        }

        /// <summary>
        /// Futbol: las placas de los equipos al lado del reloj. Los goles y los clubes son
        /// SyncVars sin hook, asi que se miran cada frame; solo se escribe si algo cambio.
        /// </summary>
        void RefreshTeams()
        {
            if (m_TeamPlateA == null || m_NetworkGameState == null) return;

            bool teams = m_NetworkGameState.IsTeamMode;
            if (m_TeamPlateA.gameObject.activeSelf != teams)
            {
                m_TeamPlateA.gameObject.SetActive(teams);
                m_TeamPlateB.gameObject.SetActive(teams);
            }

            if (!teams) return;

            // Dos equipos: A contra B. Mas (extraccion): el mio contra el mejor de los otros.
            byte teamA = FootballTeams.A, teamB = FootballTeams.B;
            if (m_NetworkGameState.TeamCount > 2)
            {
                string localPlayerId = ClientAuthPayload.Current?.PlayerId;
                var scores = m_NetworkGameState.Scores;
                for (int i = 0; i < scores.Count; i++)
                {
                    if (!string.IsNullOrEmpty(localPlayerId) && scores[i].PlayerId == localPlayerId && scores[i].Team != FootballTeams.None)
                    {
                        teamA = scores[i].Team;
                        break;
                    }
                }

                teamB = 0;
                for (byte t = 1; t <= m_NetworkGameState.TeamCount; t++)
                {
                    if (t == teamA) continue;
                    if (teamB == 0 || m_NetworkGameState.TeamScoreOf(t) > m_NetworkGameState.TeamScoreOf(teamB)) teamB = t;
                }
            }

            byte clubA = m_NetworkGameState.ClubOfTeam(teamA), clubB = m_NetworkGameState.ClubOfTeam(teamB);
            int scoreA = m_NetworkGameState.TeamScoreOf(teamA), scoreB = m_NetworkGameState.TeamScoreOf(teamB);
            string signature = $"{clubA}|{clubB}|{scoreA}|{scoreB}";
            if (signature == m_TeamSignature) return;
            m_TeamSignature = signature;

            // En la extraccion el equipo junta guita: lo que ya saco entre todos.
            string a = IsExtraction ? ExtractionRules.FormatMoney(scoreA) : scoreA.ToString();
            string b = IsExtraction ? ExtractionRules.FormatMoney(scoreB) : scoreB.ToString();
            Paint(m_TeamPlateA, m_TeamTextA, ClubColors.At(clubA), $"{ClubColors.At(clubA).Short}  {a}");
            Paint(m_TeamPlateB, m_TeamTextB, ClubColors.At(clubB), $"{b}  {ClubColors.At(clubB).Short}");

            static void Paint(Image plate, TextMeshProUGUI text, Barra barra, string value)
            {
                plate.color = barra.Primary;
                text.color = TvGraphics.InkFor(barra.Primary);
                text.text = value;
            }
        }

        void AddFeedLine(string line)
        {
            m_KillFeed.Add((line, Time.time + k_KillFeedSeconds));
            while (m_KillFeed.Count > k_KillFeedMaxLines)
            {
                m_KillFeed.RemoveAt(0);
            }
            RefreshKillFeed();
        }

        void ExpireKillFeed()
        {
            bool removed = false;
            for (int i = m_KillFeed.Count - 1; i >= 0; i--)
            {
                if (Time.time >= m_KillFeed[i].expiresAt)
                {
                    m_KillFeed.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed) RefreshKillFeed();
        }

        void RefreshKillFeed()
        {
            for (int i = 0; i < m_FeedRows.Count; i++)
            {
                bool used = i < m_KillFeed.Count;
                var row = m_FeedRows[i];
                if (row.plate.gameObject.activeSelf != used) row.plate.gameObject.SetActive(used);
                if (used) row.text.text = m_KillFeed[i].text;
            }
        }

        // ------------------------------------------------------------------ scoreboard

        void RefreshScoreboard()
        {
            if (m_ScoreboardText == null || m_NetworkGameState == null) return;

            var sorted = new List<ScoreEntry>(m_NetworkGameState.Scores.Count);
            for (int i = 0; i < m_NetworkGameState.Scores.Count; i++)
                sorted.Add(m_NetworkGameState.Scores[i]);
            sorted.Sort(ScoreEntry.CompareForRanking);

            // Highlight our own row. Match on the stable master-server PlayerId — ScoreEntry.ClientId
            // is the server-side connectionId, which a remote client never learns (its own
            // LocalConnectionId is always 0), so it can't be used to find "me".
            string localPlayerId = ClientAuthPayload.Current?.PlayerId;

            bool extraction = IsExtraction;
            if (m_ScoreboardHeader != null)
            {
                m_ScoreboardHeader.text = extraction ? "BOTÍN ASEGURADO" : IsFootball ? "EQUIPOS" : "MARCADOR";
            }

            var sb = new StringBuilder();
            for (int i = 0; i < sorted.Count; i++)
            {
                var e = sorted[i];
                bool isLocal = !string.IsNullOrEmpty(localPlayerId) && e.PlayerId == localPlayerId;

                // El nombre va en el color de su barra: es lo que hace que la tabla se lea como
                // una tribuna y no como una planilla.
                string name = $"<color=#{ClubColors.ToHex(ClubColors.ReadableOnDark(ClubColors.At(e.Club)))}>{e.PlayerName}</color>";
                string value = extraction ? RaidCell(e) : $"{e.Score} pts{(e.KilledBoss ? " <color=#F2B705>JEFE</color>" : string.Empty)}";

                // Por equipos el puesto no dice nada: va una marca del color del equipo, y la
                // tabla queda partida en dos bloques (el orden ya pone primero al que va ganando).
                string rank = e.Team != FootballTeams.None
                    ? $"<color=#{ClubColors.ToHex(ClubColors.ReadableOnDark(ClubColors.At(e.Club)))}>■</color>"
                    : i < k_RankColors.Length ? $"<color=#{k_RankColors[i]}>{i + 1}</color>" : (i + 1).ToString();
                if (isLocal)
                    sb.AppendLine($"<mark=#F2B70533>{rank}  <b>{name}</b>  {value}</mark>");
                else
                    sb.AppendLine($"{rank}  {name}  {value}");
            }
            m_ScoreboardText.text = sb.ToString();
        }

        /// <summary>
        /// Lo que dice una fila del marcador en extraccion. Lo que lleva encima cada uno se ve a
        /// proposito: saber quien va cargado es lo que convierte la cancha en una caceria.
        /// </summary>
        static string RaidCell(ScoreEntry e)
        {
            switch (e.Status)
            {
                case RaidStatus.InRaid:
                    return e.Carried > 0
                        ? $"lleva <color=#F9D652>{ExtractionRules.FormatMoney(e.Carried)}</color>"
                        : "adentro";
                case RaidStatus.Extracted:
                    return $"<color=#4DFF94>SALIÓ {ExtractionRules.FormatMoney(e.Score)}</color>";
                case RaidStatus.Down:
                    return "<color=#FF5C5C>CAYÓ</color>";
                case RaidStatus.Caught:
                    return "<color=#5C8FFF>LA CANA</color>";
                default:
                    return $"{e.Score} pts";
            }
        }

        /// <summary>
        /// Arma la grafica de transmision (direccion A): el marcador arriba al centro (rotulo del
        /// modo en rojo y reloj en tinta), la tabla y el feed a la derecha en placas oscuras, y el
        /// anuncio en una placa inclinada debajo del marcador.
        /// </summary>
        void EnsureUI()
        {
            if (m_TimerText != null) return;

            var canvasGO = new GameObject("DeathmatchHUD_Canvas");
            canvasGO.transform.SetParent(transform);

            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = UIKit.ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGO.AddComponent<GraphicRaycaster>();
            UIKit.Mark(canvasGO);

            var area = SafeAreaFitter.Create(canvasGO.transform);
            bool handheld = SafeAreaFitter.IsHandheld;

            // ── Marcador: [MODO][reloj] ──
            var bug = TvGraphics.Row(area, "Marcador");
            TvGraphics.Pin(bug, new Vector2(0.5f, 1f), new Vector2(0f, -18f));
            m_TeamPlateA = TvGraphics.Plate(bug, "EquipoA", UIColors.Panel, skew: false, new Vector2(18f, 4f));
            m_TeamTextA = TvGraphics.Label(m_TeamPlateA.transform, "Texto", string.Empty, handheld ? 36f : 44f, UIColors.Crema, display: true);
            m_TeamPlateA.gameObject.SetActive(false);
            m_ModeTag = TvGraphics.Plate(bug, "Modo", UIColors.RojoFilete, skew: false, new Vector2(18f, 6f));
            m_TimerLabel = TvGraphics.Label(m_ModeTag.transform, "ModoTexto", "PARTIDA", handheld ? 22f : 24f, UIColors.Crema, display: true);
            var clock = TvGraphics.Plate(bug, "Reloj", UIColors.Tinta, skew: false, new Vector2(22f, 4f), 8f);
            TvGraphics.Label(clock.transform, "Icono", UIGlyphs.Clock, handheld ? 26f : 30f, UIColors.Crema, display: false).font = UIFonts.Icons;
            m_TimerText = TvGraphics.Label(clock.transform, "Timer", "0:00", handheld ? 36f : 44f, UIColors.Crema, display: true);
            m_TeamPlateB = TvGraphics.Plate(bug, "EquipoB", UIColors.Panel, skew: false, new Vector2(18f, 4f));
            m_TeamTextB = TvGraphics.Label(m_TeamPlateB.transform, "Texto", string.Empty, handheld ? 36f : 44f, UIColors.Crema, display: true);
            m_TeamPlateB.gameObject.SetActive(false);

            // ── Columna derecha: tabla y feed, debajo del boton de pausa ──
            var right = TvGraphics.Column(area, "Derecha", 10f, TextAnchor.UpperRight);
            TvGraphics.Pin(right, new Vector2(1f, 1f), new Vector2(-16f, -k_TopRightGutter));

            var board = TvGraphics.Column(right, "Tabla", 0f, TextAnchor.UpperRight, fit: false);
            var head = TvGraphics.Plate(board, "TablaRotulo", UIColors.AzulBoca, skew: false, new Vector2(14f, 4f), 6f);
            TvGraphics.Label(head.transform, "Icono", UIGlyphs.Trophy, 20f, UIColors.Oro, display: false).font = UIFonts.Icons;
            m_ScoreboardHeader = TvGraphics.Label(head.transform, "Titulo", "MARCADOR", 20f, UIColors.Crema, display: true);
            var rows = TvGraphics.Plate(board, "TablaFilas", HudSkin.PanelColor, skew: false, new Vector2(14f, 8f));
            m_ScoreboardText = TvGraphics.Label(rows.transform, "Scoreboard", string.Empty, handheld ? 20f : 19f, UIColors.Crema,
                display: false, TextAlignmentOptions.TopRight);
            m_ScoreboardText.font = UIFonts.Body;
            m_ScoreboardText.lineSpacing = 8f;

            var feed = TvGraphics.Column(right, "Feed", 6f, TextAnchor.UpperRight, fit: false);
            for (int i = 0; i < k_KillFeedMaxLines; i++)
            {
                var plate = TvGraphics.Plate(feed, "Linea" + i, HudSkin.PanelColor, skew: false, new Vector2(12f, 5f));
                var text = TvGraphics.Label(plate.transform, "Texto", string.Empty, 17f, UIColors.Crema, display: false,
                    TextAlignmentOptions.Right);
                text.font = UIFonts.Body;
                plate.gameObject.SetActive(false);
                m_FeedRows.Add((plate, text));
            }

            // ── Anuncio ──
            var banner = TvGraphics.Row(area, "Anuncio");
            TvGraphics.Pin(banner, new Vector2(0.5f, 1f), new Vector2(0f, handheld ? -96f : -120f));
            m_AnnouncementPlate = TvGraphics.Plate(banner, "Placa", UIColors.VerdeCancha, skew: true, new Vector2(30f, 6f));
            m_AnnouncementText = TvGraphics.Label(m_AnnouncementPlate.transform, "Announcement", string.Empty,
                handheld ? 34f : 46f, UIColors.Crema, display: true);
            m_AnnouncementPlate.gameObject.SetActive(false);

            ShowTimerLabel(m_NetworkGameState != null && m_NetworkGameState.Phase == MatchPhase.Warmup);
        }
    }
}
