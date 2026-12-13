using System.Collections.Generic;
using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// El futbol se juega por equipos: dos colores en la cancha y el gol es del equipo. Aca esta
    /// todo lo que se puede decidir sin red ni escena, para testearlo.
    /// </summary>
    /// <remarks>
    /// <para>Los equipos son <see cref="A"/> y <see cref="B"/>; <see cref="None"/> es "no juega
    /// por equipos" (los otros modos). El 0 queda para <see cref="None"/> a proposito: es el valor
    /// por defecto de un <see cref="ScoreEntry"/>, asi una fila de deathmatch nunca cae en un
    /// equipo por accidente.</para>
    ///
    /// <para>El equipo A defiende el arco A y ataca el B. Un gol en el arco A es del equipo B,
    /// lo haya hecho quien lo haya hecho: el gol en contra cuenta para el rival, como en la cancha.</para>
    /// </remarks>
    public static class FootballTeams
    {
        public const byte None = 0;
        public const byte A = 1;
        public const byte B = 2;

        // La extraccion puede tener mas: hasta cuatro equipos.
        public const byte C = 3;
        public const byte D = 4;
        public const int MaxTeams = 4;

        /// <summary>
        /// Cuantos equipos tiene una extraccion de <paramref name="players"/> jugadores (bots
        /// incluidos): de a dos cuando alcanza, pero nunca menos de tres si hay al menos tres
        /// jugadores, y como mucho <see cref="MaxTeams"/>. 4 jugadores: 3 equipos (2, 1, 1);
        /// 6: tres duplas; 8: cuatro duplas.
        /// </summary>
        public static int ExtractionTeamCount(int players)
        {
            if (players <= 2) return 2;
            return Mathf.Clamp((players + 1) / 2, 3, MaxTeams);
        }

        /// <summary>
        /// Los clubes de <paramref name="count"/> equipos: el primero, el mas elegido; cada uno de
        /// los siguientes, el mas elegido de los que se distinguen de todos los anteriores, y si
        /// no queda ninguno elegido, el que mas contrasta con el mas parecido de los anteriores.
        /// Con dos equipos da lo mismo que <see cref="PickClubs(IReadOnlyList{int}, out byte, out byte)"/>.
        /// </summary>
        public static byte[] PickClubs(IReadOnlyList<int> chosen, int count)
        {
            int total = ClubColors.All.Length;
            count = Mathf.Clamp(count, 1, Mathf.Min(MaxTeams, total));
            var votes = new int[total];
            if (chosen != null)
            {
                foreach (int club in chosen)
                {
                    if (ClubColors.IsValid(club)) votes[club]++;
                }
            }

            var picked = new List<int>();
            int first = 0;
            for (int i = 1; i < total; i++)
            {
                if (votes[i] > votes[first]) first = i;
            }

            picked.Add(first);
            while (picked.Count < count)
            {
                int next = -1;
                for (int i = 0; i < total; i++)
                {
                    if (picked.Contains(i) || votes[i] == 0 || !DistinctFromAll(i, picked)) continue;
                    if (next < 0 || votes[i] > votes[next]) next = i;
                }

                if (next < 0)
                {
                    float best = -1f;
                    for (int i = 0; i < total; i++)
                    {
                        if (picked.Contains(i)) continue;
                        float worst = float.MaxValue;
                        foreach (int p in picked) worst = Mathf.Min(worst, Contrast(p, i));
                        if (worst > best)
                        {
                            best = worst;
                            next = i;
                        }
                    }
                }

                picked.Add(Mathf.Max(0, next));
            }

            var clubs = new byte[picked.Count];
            for (int i = 0; i < clubs.Length; i++) clubs[i] = (byte)picked[i];
            return clubs;
        }

        static bool DistinctFromAll(int club, List<int> picked)
        {
            foreach (int p in picked)
            {
                if (!Distinct(p, club)) return false;
            }

            return true;
        }

        /// <summary>
        /// A que equipo va un jugador que entra, entre <c>counts.Length</c> equipos (el equipo
        /// <c>i</c> es el <c>i + 1</c>). Al de su club si ese no es mas grande que ninguno; si no,
        /// al mas chico (el primero, si empatan). La diferencia nunca pasa de uno.
        /// </summary>
        public static byte Assign(int[] counts, int chosenClub, byte[] clubs)
        {
            int smallest = 0;
            for (int i = 1; i < counts.Length; i++)
            {
                if (counts[i] < counts[smallest]) smallest = i;
            }

            for (int i = 0; i < counts.Length && i < clubs.Length; i++)
            {
                if (clubs[i] == chosenClub && counts[i] <= counts[smallest]) return (byte)(i + 1);
            }

            return (byte)(smallest + 1);
        }

        /// <summary>
        /// Por debajo de esta distancia entre colores principales, dos camisetas se confunden en
        /// la cancha: rojo contra rojo y negro (0,10), o azul oscuro contra negro (0,51), que de
        /// noche son la misma mancha.
        /// </summary>
        public const float MinContrast = 0.55f;

        /// <summary>
        /// Los dos clubes de la partida. El A es el mas elegido; el B, el mas elegido de los que
        /// se distinguen bien del A, y si nadie eligio uno distinguible, el que mas contrasta.
        /// Los empates van por el orden de <see cref="ClubColors.All"/>, asi el resultado no
        /// depende del orden en que se conectaron.
        /// </summary>
        public static void PickClubs(IReadOnlyList<int> chosen, out byte clubA, out byte clubB)
        {
            int count = ClubColors.All.Length;
            var votes = new int[count];
            if (chosen != null)
            {
                foreach (int club in chosen)
                {
                    if (ClubColors.IsValid(club)) votes[club]++;
                }
            }

            int a = 0;
            for (int i = 1; i < count; i++)
            {
                if (votes[i] > votes[a]) a = i;
            }

            int b = -1;
            for (int i = 0; i < count; i++)
            {
                if (i == a || votes[i] == 0 || !Distinct(a, i)) continue;
                if (b < 0 || votes[i] > votes[b]) b = i;
            }

            if (b < 0)
            {
                float best = -1f;
                for (int i = 0; i < count; i++)
                {
                    if (i == a) continue;
                    float contrast = Contrast(a, i);
                    if (contrast > best)
                    {
                        best = contrast;
                        b = i;
                    }
                }
            }

            clubA = (byte)a;
            clubB = (byte)Mathf.Max(0, b);
        }

        /// <summary>True si las camisetas de los dos clubes no se confunden.</summary>
        public static bool Distinct(int clubA, int clubB) => Contrast(clubA, clubB) >= MinContrast;

        /// <summary>Distancia entre los colores principales (RGB, 0 a ~1,7).</summary>
        public static float Contrast(int clubA, int clubB)
        {
            var p = ClubColors.At(clubA).Primary;
            var q = ClubColors.At(clubB).Primary;
            return Mathf.Sqrt((p.r - q.r) * (p.r - q.r) + (p.g - q.g) * (p.g - q.g) + (p.b - q.b) * (p.b - q.b));
        }

        /// <summary>
        /// A que equipo va un jugador que entra. Al de su club si eso no desparejo los equipos;
        /// si no, al mas chico. Asi la diferencia nunca pasa de uno, entre de a uno o todos juntos.
        /// </summary>
        public static byte Assign(int playersInA, int playersInB, int chosenClub, byte clubA, byte clubB)
        {
            if (chosenClub == clubA && playersInA <= playersInB) return A;
            if (chosenClub == clubB && playersInB <= playersInA) return B;
            return playersInA <= playersInB ? A : B;
        }

        /// <summary>El club de un equipo.</summary>
        public static byte ClubOf(byte team, byte clubA, byte clubB) => team == B ? clubB : clubA;

        /// <summary>El otro equipo.</summary>
        public static byte Rival(byte team) => team == A ? B : team == B ? A : None;

        /// <summary>De quien es un gol: el que entra en el arco A es del equipo B, y al reves.</summary>
        public static byte ScorerOf(bool intoGoalA) => intoGoalA ? B : A;

        /// <summary>El arco que defiende un equipo.</summary>
        public static Vector3 OwnGoal(byte team, Vector3 goalA, Vector3 goalB) => team == B ? goalB : goalA;

        /// <summary>El arco que ataca un equipo.</summary>
        public static Vector3 TargetGoal(byte team, Vector3 goalA, Vector3 goalB) => team == B ? goalA : goalB;

        /// <summary>True si los dos juegan para el mismo equipo. Sin equipo, nadie es compañero.</summary>
        public static bool Teammates(byte a, byte b) => a != None && a == b;

        /// <summary>
        /// True si <paramref name="point"/> esta en la mitad que defiende <paramref name="team"/>:
        /// mas cerca de su arco que del otro.
        /// </summary>
        public static bool InOwnHalf(byte team, Vector3 point, Vector3 goalA, Vector3 goalB)
        {
            var own = FootballLogic.Flat(point - OwnGoal(team, goalA, goalB)).sqrMagnitude;
            var other = FootballLogic.Flat(point - TargetGoal(team, goalA, goalB)).sqrMagnitude;
            return own <= other;
        }
    }
}
