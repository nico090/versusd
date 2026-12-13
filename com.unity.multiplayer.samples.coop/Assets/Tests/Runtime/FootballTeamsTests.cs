using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// Futbol y extraccion por equipos: dos colores que se distingan, equipos parejos, el gol
    /// para el equipo que ataca ese arco, y la tabla con el equipo ganador arriba.
    /// </summary>
    public class FootballTeamsTests
    {
        static int Index(Barra barra) => System.Array.IndexOf(ClubColors.All, barra);

        [Test]
        public void ElClubMasElegidoEsElAYElBSeDistingue()
        {
            int azul = Index(ClubColors.AzulAmarillo), rojo = Index(ClubColors.Rojo);
            FootballTeams.PickClubs(new List<int> { rojo, azul, rojo }, out byte a, out byte b);
            Assert.AreEqual(rojo, a);
            Assert.AreEqual(azul, b);
        }

        [Test]
        public void DosClubesParecidosNoJueganEntreSi()
        {
            // Rojo contra rojo y negro: de lejos son la misma camiseta.
            int rojo = Index(ClubColors.Rojo), rojoNegro = Index(ClubColors.RojoNegro);
            FootballTeams.PickClubs(new List<int> { rojo, rojo, rojoNegro }, out byte a, out byte b);
            Assert.AreEqual(rojo, a);
            Assert.AreNotEqual(rojoNegro, (int)b);
            Assert.IsTrue(FootballTeams.Distinct(a, b));
        }

        [Test]
        public void TodosConElMismoClubIgualHayDosColores()
        {
            int azul = Index(ClubColors.AzulAmarillo);
            FootballTeams.PickClubs(new List<int> { azul, azul, azul, azul }, out byte a, out byte b);
            Assert.AreEqual(azul, a);
            Assert.AreNotEqual(a, b);
            Assert.IsTrue(FootballTeams.Distinct(a, b));
        }

        [Test]
        public void LosEquiposQuedanParejos()
        {
            // Cinco que eligieron el club A: no pueden ir los cinco al A.
            byte clubA = 0, clubB = 1;
            int inA = 0, inB = 0;
            for (int i = 0; i < 5; i++)
            {
                if (FootballTeams.Assign(inA, inB, clubA, clubA, clubB) == FootballTeams.A) inA++;
                else inB++;
            }

            Assert.LessOrEqual(Mathf.Abs(inA - inB), 1);
        }

        [Test]
        public void SeRespetaElClubSiNoDesparejo()
        {
            Assert.AreEqual(FootballTeams.B, FootballTeams.Assign(1, 1, 1, 0, 1));
            Assert.AreEqual(FootballTeams.A, FootballTeams.Assign(1, 1, 0, 0, 1));
            // Un club que no juega: al equipo mas chico.
            Assert.AreEqual(FootballTeams.B, FootballTeams.Assign(2, 1, 5, 0, 1));
        }

        [Test]
        public void ElGolEsDelEquipoQueAtacaEseArco()
        {
            Assert.AreEqual(FootballTeams.B, FootballTeams.ScorerOf(intoGoalA: true));
            Assert.AreEqual(FootballTeams.A, FootballTeams.ScorerOf(intoGoalA: false));

            var goalA = new Vector3(-10f, 0f, 0f);
            var goalB = new Vector3(10f, 0f, 0f);
            Assert.AreEqual(goalB, FootballTeams.TargetGoal(FootballTeams.A, goalA, goalB));
            Assert.IsTrue(FootballTeams.InOwnHalf(FootballTeams.A, new Vector3(-3f, 0f, 4f), goalA, goalB));
            Assert.IsFalse(FootballTeams.InOwnHalf(FootballTeams.B, new Vector3(-3f, 0f, 4f), goalA, goalB));
        }

        [Test]
        public void SinEquipoNadieEsCompanero()
        {
            Assert.IsFalse(FootballTeams.Teammates(FootballTeams.None, FootballTeams.None));
            Assert.IsTrue(FootballTeams.Teammates(FootballTeams.A, FootballTeams.A));
            Assert.IsFalse(FootballTeams.Teammates(FootballTeams.A, FootballTeams.B));
        }

        [Test]
        public void LaTablaPoneArribaAlEquipoGanador()
        {
            // El mejor del equipo que perdio tiene mas puntos propios que todos los del ganador.
            var crack = new ScoreEntry { PlayerNumber = 1, Team = FootballTeams.B, TeamScore = 1, Score = 9 };
            var ganador = new ScoreEntry { PlayerNumber = 2, Team = FootballTeams.A, TeamScore = 3, Score = 0 };
            var lista = new List<ScoreEntry> { crack, ganador };
            lista.Sort(ScoreEntry.CompareForRanking);
            Assert.AreEqual(FootballTeams.A, lista[0].Team);
        }

        [Test]
        public void SinEquiposLaTablaSigueSiendoDeAUno()
        {
            var a = new ScoreEntry { PlayerNumber = 1, Score = 2 };
            var b = new ScoreEntry { PlayerNumber = 2, Score = 5 };
            var lista = new List<ScoreEntry> { a, b };
            lista.Sort(ScoreEntry.CompareForRanking);
            Assert.AreEqual(5, lista[0].Score);
        }
    
        [Test]
        public void LaExtraccionTieneMasDeDosEquiposCuandoHayGente()
        {
            Assert.AreEqual(2, FootballTeams.ExtractionTeamCount(2));
            Assert.AreEqual(3, FootballTeams.ExtractionTeamCount(3));
            Assert.AreEqual(3, FootballTeams.ExtractionTeamCount(4));
            Assert.AreEqual(3, FootballTeams.ExtractionTeamCount(6));
            Assert.AreEqual(4, FootballTeams.ExtractionTeamCount(8));
            Assert.AreEqual(4, FootballTeams.ExtractionTeamCount(20));
        }

        [Test]
        public void CadaEquipoTieneSuClubYNoSeRepite()
        {
            var clubs = FootballTeams.PickClubs(new List<int> { 0, 0, 0, 0 }, 4);
            Assert.AreEqual(4, clubs.Length);
            for (int i = 0; i < clubs.Length; i++)
            for (int j = i + 1; j < clubs.Length; j++)
            {
                Assert.AreNotEqual(clubs[i], clubs[j], "dos equipos con el mismo club");
            }
        }

        [Test]
        public void ConDosEquiposElegirClubesDaLoMismoQueAntes()
        {
            var chosen = new List<int> { 1, 2, 1, 3 };
            FootballTeams.PickClubs(chosen, out byte a, out byte b);
            var clubs = FootballTeams.PickClubs(chosen, 2);
            Assert.AreEqual(a, clubs[0]);
            Assert.AreEqual(b, clubs[1]);
        }

        [Test]
        public void ConVariosEquiposQuedanParejos()
        {
            var clubs = new byte[] { 0, 1, 2 };
            var counts = new int[3];
            for (int n = 0; n < 7; n++)
            {
                byte team = FootballTeams.Assign(counts, 0, clubs);
                counts[team - 1]++;
                int max = Mathf.Max(counts[0], Mathf.Max(counts[1], counts[2]));
                int min = Mathf.Min(counts[0], Mathf.Min(counts[1], counts[2]));
                Assert.LessOrEqual(max - min, 1);
            }
        }
    }
}
