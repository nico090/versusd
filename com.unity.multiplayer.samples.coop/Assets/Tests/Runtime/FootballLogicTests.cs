using NUnit.Framework;
using UnityEngine;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// La pelota: que salga para el lado correcto, que frene, que rebote perdiendo fuerza, y que
    /// los arcos queden en las puntas del lado largo de la cancha.
    /// </summary>
    public class FootballLogicTests
    {
        [Test]
        public void AKickSendsTheBallAwayFromTheKicker()
        {
            var velocity = FootballLogic.Kick(new Vector3(1f, 0f, 0f), Vector3.zero, Vector3.zero);

            Assert.Greater(velocity.x, 0f);
            Assert.AreEqual(0f, velocity.y);
            Assert.AreEqual(FootballRules.KickSpeed, velocity.magnitude, 1e-3f);
        }

        [Test]
        public void AKickNeverPassesTheSpeedCap()
        {
            var velocity = FootballLogic.Kick(new Vector3(1f, 0f, 0f), Vector3.zero, new Vector3(100f, 0f, 0f));

            Assert.LessOrEqual(velocity.magnitude, FootballRules.MaxSpeed + 1e-3f);
        }

        [Test]
        public void StandingOnTheBallStillKicksItSomewhere()
        {
            var velocity = FootballLogic.Kick(Vector3.zero, Vector3.zero, Vector3.zero);

            Assert.Greater(velocity.magnitude, 0f);
        }

        [Test]
        public void TheBallRollsAndStops()
        {
            var position = Vector3.zero;
            var velocity = new Vector3(FootballRules.KickSpeed, 0f, 0f);
            for (int i = 0; i < 60 * 20; i++)
            {
                FootballLogic.Step(ref position, ref velocity, 1f / 60f);
            }

            Assert.AreEqual(Vector3.zero, velocity);
            // Un tiro fuerte rueda una distancia de cancha, no de estadio.
            Assert.That(position.x, Is.InRange(5f, 15f));
        }

        [Test]
        public void ABounceReversesAndLosesStrength()
        {
            var bounced = FootballLogic.Bounce(new Vector3(10f, 0f, 0f), new Vector3(-1f, 0f, 0f));

            Assert.Less(bounced.x, 0f);
            Assert.AreEqual(10f * FootballRules.WallRestitution, bounced.magnitude, 1e-3f);
        }

        [Test]
        public void GoalsGoAtTheEndsOfTheLongSide()
        {
            FootballLogic.PlaceGoals(new Vector3(-30f, 0f, -10f), new Vector3(30f, 0f, 10f),
                out var a, out var b, pullIn: 3f);

            Assert.AreEqual(-27f, a.x, 1e-3f);
            Assert.AreEqual(27f, b.x, 1e-3f);
            Assert.AreEqual(0f, a.z, 1e-3f);
        }

        // Arco en x = 10 con la boca mirando al medio (-x): la red va de x = 10 a x = 11,6.
        static readonly Vector3 s_Goal = new Vector3(10f, 0f, 0f);
        static readonly Vector3 s_Inward = Vector3.left;

        [Test]
        public void SoloEsGolConLaPelotaEnteraPasadaLaLinea()
        {
            float r = FootballRules.BallRadius;

            Assert.IsFalse(FootballLogic.FullyIn(new Vector3(10f + r * 0.5f, 0f, 0f), s_Goal, s_Inward), "pisando la linea");
            Assert.IsTrue(FootballLogic.FullyIn(new Vector3(10f + r + 0.05f, 3f, 0f), s_Goal, s_Inward), "entera adentro, a cualquier altura");
            Assert.IsFalse(FootballLogic.FullyIn(new Vector3(10.8f, 0f, 3f), s_Goal, s_Inward), "afuera del palo");
            Assert.IsFalse(FootballLogic.FullyIn(new Vector3(9f, 0f, 0f), s_Goal, s_Inward), "en la cancha");
        }

        [Test]
        public void EntraPorLaBocaYNoPorAtrasNiPorElCostado()
        {
            // De frente, por el medio: cruza la boca y la red no la frena.
            Assert.IsTrue(FootballLogic.CrossesMouth(new Vector3(9.8f, 0f, 0f), new Vector3(10.2f, 0f, 0f), s_Goal, s_Inward));
            Assert.IsFalse(FootballLogic.HitsGoalFrame(new Vector3(9.8f, 0f, 0f), new Vector3(10.2f, 0f, 0f), s_Goal, s_Inward, out _));

            // Por atras: la red la rebota.
            Assert.IsTrue(FootballLogic.HitsGoalFrame(new Vector3(12.2f, 0f, 0f), new Vector3(11.8f, 0f, 0f), s_Goal, s_Inward, out var back));
            Assert.AreEqual(0f, Vector3.Cross(back, Vector3.right).magnitude, 1e-3f);

            // Por el costado: la red la rebota.
            Assert.IsTrue(FootballLogic.HitsGoalFrame(new Vector3(10.8f, 0f, 3.2f), new Vector3(10.8f, 0f, 2.8f), s_Goal, s_Inward, out var side));
            Assert.AreEqual(0f, Vector3.Dot(side, Vector3.right), 1e-3f);

            // Contra el palo: no entra.
            Assert.IsFalse(FootballLogic.CrossesMouth(new Vector3(9.8f, 0f, 2.45f), new Vector3(10.2f, 0f, 2.45f), s_Goal, s_Inward));
            Assert.IsTrue(FootballLogic.HitsGoalFrame(new Vector3(9.8f, 0f, 2.45f), new Vector3(10.2f, 0f, 2.45f), s_Goal, s_Inward, out _));
        }

        [Test]
        public void AdentroDeLaRedLaPelotaNoSeSale()
        {
            Assert.IsTrue(FootballLogic.HitsGoalFrame(new Vector3(11f, 0f, 0f), new Vector3(11.5f, 0f, 0f), s_Goal, s_Inward, out _), "por el fondo");
            Assert.IsTrue(FootballLogic.HitsGoalFrame(new Vector3(11f, 0f, 2f), new Vector3(11f, 0f, 2.3f), s_Goal, s_Inward, out _), "por el costado");
            Assert.IsFalse(FootballLogic.HitsGoalFrame(new Vector3(10.5f, 0f, 0f), new Vector3(10.1f, 0f, 0f), s_Goal, s_Inward, out _), "por la boca sale");
        }

        [Test]
        public void DetrasDelArcoLaPelotaNoQuedaTrabada()
        {
            // Detras de la red, alejandose (hacia la pared) o yendo de costado: se mueve.
            Assert.IsFalse(FootballLogic.HitsGoalFrame(new Vector3(12.5f, 0f, 0f), new Vector3(13f, 0f, 0f), s_Goal, s_Inward, out _), "hacia la pared");
            Assert.IsFalse(FootballLogic.HitsGoalFrame(new Vector3(12.5f, 0f, 0f), new Vector3(12.5f, 0f, 0.5f), s_Goal, s_Inward, out _), "de costado");

            // Pegada a la red por atras (en el borde de la caja): se puede ir.
            Assert.IsFalse(FootballLogic.HitsGoalFrame(new Vector3(11.8f, 0f, 0f), new Vector3(12.2f, 0f, 0f), s_Goal, s_Inward, out _), "pegada, alejandose");

            // Adentro, contra el fondo, volviendo hacia la boca: sale.
            Assert.IsFalse(FootballLogic.HitsGoalFrame(new Vector3(11.4f, 0f, 0f), new Vector3(11.2f, 0f, 0f), s_Goal, s_Inward, out _), "adentro, volviendo");
        }

        [Test]
        public void ConLaPelotaDetrasDelArcoElBotLaSacaAlFrente()
        {
            // De frente, apunta adentro de la red.
            var front = FootballLogic.ShotTarget(new Vector3(4f, 0f, 1f), s_Goal, s_Inward);
            Assert.Greater(front.x, 10f);

            // Detras del arco, apunta por afuera del palo, hacia la cancha.
            var behind = FootballLogic.ShotTarget(new Vector3(12.5f, 0f, 0.5f), s_Goal, s_Inward);
            Assert.Less(behind.x, 10f);
            Assert.Greater(Mathf.Abs(behind.z), FootballRules.GoalWidth * 0.5f);
        }

        [Test]
        public void InFootballModeOnlyGoalsScoreAndTheFinalStretchDoublesThem()
        {
            Assert.IsFalse(MatchSettings.KillsScore(GameMode.Football));
            Assert.IsFalse(MatchSettings.KillsScore(GameMode.Extraction));
            Assert.IsTrue(MatchSettings.KillsScore(GameMode.Deathmatch));
            Assert.AreEqual(2 * FootballLogic.GoalReward(GameMode.Football),
                FootballLogic.GoalReward(GameMode.Football, finalStretch: true));
        }

        [Test]
        public void TheModeSelectorCyclesThroughAllThreeModes()
        {
            Assert.AreEqual(GameMode.Extraction, MatchSettings.Next(GameMode.Deathmatch));
            Assert.AreEqual(GameMode.Football, MatchSettings.Next(GameMode.Extraction));
            Assert.AreEqual(GameMode.Deathmatch, MatchSettings.Next(GameMode.Football));
        }

        [Test]
        public void ABotOutOfPositionGoesBehindTheBallFirst()
        {
            var ball = Vector3.zero;
            var goal = new Vector3(10f, 0f, 0f);

            // Entre la pelota y el arco: si caminara derecho a la pelota la patearia para atras.
            var target = FootballLogic.BotApproachPoint(new Vector3(3f, 0f, 0f), ball, goal);

            Assert.Less(target.x, ball.x);
        }

        [Test]
        public void ABotLinedUpBehindTheBallPushesItTowardsTheGoal()
        {
            var ball = Vector3.zero;
            var goal = new Vector3(10f, 0f, 0f);

            var target = FootballLogic.BotApproachPoint(new Vector3(-1f, 0f, 0.2f), ball, goal);

            Assert.Greater(target.x, ball.x);
            // Y la patada que resulta de pisarla desde ahi sale hacia el arco.
            var kick = FootballLogic.Kick(ball, new Vector3(-1f, 0f, 0.2f), Vector3.zero);
            Assert.Greater(kick.x, 0f);
        }

        [Test]
        public void BotsAimAtTheGoalClosestToTheBall()
        {
            var a = new Vector3(-10f, 0f, 0f);
            var b = new Vector3(10f, 0f, 0f);

            Assert.AreEqual(b, FootballLogic.NearestGoal(new Vector3(4f, 0f, 0f), a, b));
            Assert.AreEqual(a, FootballLogic.NearestGoal(new Vector3(-4f, 0f, 0f), a, b));
        }

        [Test]
        public void AGoalIsWorthPointsOrCashDependingOnTheMode()
        {
            Assert.AreEqual(FootballRules.DeathmatchGoalPoints, FootballLogic.GoalReward(GameMode.Deathmatch));
            Assert.AreEqual(FootballRules.ExtractionGoalCash, FootballLogic.GoalReward(GameMode.Extraction));
        }
    }
}
