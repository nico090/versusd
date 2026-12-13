using NUnit.Framework;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using VersusD.Gameplay.Messages;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// Las reglas de puntaje. Casi todo lo que hay aca fue un bug en algun momento: el suicidio que
    /// pagaba, el farmeo de imps durante el calentamiento, y el jugador que hosteaba —connectionId
    /// 0— al que no se le acreditaban las muertes.
    /// </summary>
    public class DeathmatchScoringTests
    {
        static LifeStateChangedEventMessage Death(ulong killer, ulong victim, bool victimIsNpc = false,
            bool killerIsNpc = false, CharacterTypeEnum victimType = CharacterTypeEnum.Tank)
        {
            return new LifeStateChangedEventMessage
            {
                NewLifeState = victimIsNpc ? LifeState.Dead : LifeState.Fainted,
                CharacterType = victimType,
                CharacterName = "victima",
                KillerClientId = killer,
                KillerIsNpc = killerIsNpc,
                KillerName = "asesino",
                VictimClientId = victim,
                VictimIsNpc = victimIsNpc,
            };
        }

        [Test]
        public void PlayerKillPaysTheFlatValueAndCountsAsOne()
        {
            var award = DeathmatchScoring.Resolve(Death(killer: 1, victim: 2), MatchPhase.Normal);

            Assert.IsTrue(award.Scores);
            Assert.AreEqual(DeathmatchRules.PointsPerPlayerKill, award.Points);
            Assert.AreEqual(1, award.PlayerKills);
            Assert.AreEqual(0, award.NpcKills);
            Assert.IsFalse(award.KilledBoss);
            Assert.IsTrue(award.ShowsInKillFeed, "una muerte entre jugadores tiene que salir en el feed");
        }

        [Test]
        public void PlayerKillIsWorthDoubleInTheFinalPhase()
        {
            var award = DeathmatchScoring.Resolve(Death(killer: 1, victim: 2), MatchPhase.DoubleKills);

            Assert.AreEqual(DeathmatchRules.PointsPerPlayerKill * DeathmatchRules.DoubleKillsMultiplier,
                award.Points);
            Assert.AreEqual(1, award.PlayerKills, "sigue siendo una sola muerte, valga lo que valga");
        }

        [Test]
        public void HostKillsCountEvenThoughItsClientIdIsZero()
        {
            // En una partida P2P el host tiene legitimamente el connectionId 0, asi que "sin
            // atacante" no se puede deducir del id: se lee de KillerIsNpc y de ningun otro lado.
            var award = DeathmatchScoring.Resolve(Death(killer: 0, victim: 3), MatchPhase.Normal);

            Assert.IsTrue(award.Scores);
            Assert.AreEqual(DeathmatchRules.PointsPerPlayerKill, award.Points);
        }

        [Test]
        public void SuicideDoesNotPay()
        {
            var award = DeathmatchScoring.Resolve(Death(killer: 4, victim: 4), MatchPhase.Normal);

            Assert.IsFalse(award.Scores, "matarse a uno mismo fue un exploit de puntos gratis");
        }

        [Test]
        public void DeathWithoutAPlayerAttackerPaysNobody()
        {
            var award = DeathmatchScoring.Resolve(
                Death(killer: 0, victim: 2, killerIsNpc: true), MatchPhase.Normal);

            Assert.IsFalse(award.Scores);
        }

        [Test]
        public void NothingScoresDuringWarmup()
        {
            var player = DeathmatchScoring.Resolve(Death(killer: 1, victim: 2), MatchPhase.Warmup);
            var imp = DeathmatchScoring.Resolve(
                Death(killer: 1, victim: 9, victimIsNpc: true, victimType: CharacterTypeEnum.Imp),
                MatchPhase.Warmup);

            Assert.IsFalse(player.Scores);
            Assert.IsFalse(imp.Scores, "farmear imps en el tutorial daba ventaja antes de arrancar");
        }

        [Test]
        public void ImpKillPaysOnePointAndStaysOutOfTheFeed()
        {
            var award = DeathmatchScoring.Resolve(
                Death(killer: 1, victim: 9, victimIsNpc: true, victimType: CharacterTypeEnum.Imp),
                MatchPhase.Normal);

            Assert.IsTrue(award.Scores);
            Assert.AreEqual(DeathmatchRules.PointsPerNpcKill, award.Points);
            Assert.AreEqual(1, award.NpcKills);
            Assert.AreEqual(0, award.PlayerKills);
            Assert.IsFalse(award.ShowsInKillFeed, "a un punto cada uno inundarian el feed");
        }

        [Test]
        public void BossKillPaysItsOwnPrizeAndIsNotDoubled()
        {
            var normal = DeathmatchScoring.Resolve(
                Death(killer: 1, victim: 9, victimIsNpc: true, victimType: CharacterTypeEnum.ImpBoss),
                MatchPhase.Normal);
            var doubled = DeathmatchScoring.Resolve(
                Death(killer: 1, victim: 9, victimIsNpc: true, victimType: CharacterTypeEnum.ImpBoss),
                MatchPhase.DoubleKills);

            Assert.AreEqual(DeathmatchRules.PointsPerBossKill, normal.Points);
            Assert.AreEqual(DeathmatchRules.PointsPerBossKill, doubled.Points,
                "la fase final duplica muertes entre jugadores, no el golpe final al boss");
            Assert.IsTrue(normal.KilledBoss);
            Assert.IsTrue(normal.ShowsInKillFeed);
            Assert.AreEqual(0, normal.NpcKills, "el boss no cuenta en el contador de imps");
        }

        [Test]
        public void ImpKillCreditsTheKillerEvenIfTheImpSharesItsClientId()
        {
            // La regla de suicidio compara ids, y los NPC no tienen cliente propio: si se aplicara
            // tambien a ellos, matar un imp con el id equivocado no pagaria.
            var award = DeathmatchScoring.Resolve(
                Death(killer: 0, victim: 0, victimIsNpc: true, victimType: CharacterTypeEnum.Imp),
                MatchPhase.Normal);

            Assert.IsTrue(award.Scores);
        }

        [Test]
        public void ADamageEventThatIsNotADeathScoresNothing()
        {
            var msg = Death(killer: 1, victim: 2);
            msg.NewLifeState = LifeState.Alive;

            Assert.IsFalse(DeathmatchScoring.Resolve(msg, MatchPhase.Normal).Scores);
        }

        [Test]
        public void PlayerKillValueOnlyDoublesInTheFinalPhase()
        {
            Assert.AreEqual(DeathmatchRules.PointsPerPlayerKill, DeathmatchScoring.PlayerKillValue(MatchPhase.Normal));
            Assert.AreEqual(DeathmatchRules.PointsPerPlayerKill, DeathmatchScoring.PlayerKillValue(MatchPhase.Ended));
            Assert.AreEqual(DeathmatchRules.PointsPerPlayerKill * DeathmatchRules.DoubleKillsMultiplier,
                DeathmatchScoring.PlayerKillValue(MatchPhase.DoubleKills));
        }

        [Test]
        public void CaerseDelEscenarioEsMasQueBajarDeUnTecho()
        {
            // Bajar de una tarima o un techo no mata; caer al vacio si.
            Assert.IsFalse(DeathmatchRules.FellOff(-0.5f, 0f));
            Assert.IsFalse(DeathmatchRules.FellOff(-DeathmatchRules.FallDeathDepth + 0.1f, 0f));
            Assert.IsTrue(DeathmatchRules.FellOff(-DeathmatchRules.FallDeathDepth - 0.1f, 0f));
            // El piso es donde aparecio, no el cero del mundo.
            Assert.IsFalse(DeathmatchRules.FellOff(-3f, 2f));
            Assert.IsTrue(DeathmatchRules.FellOff(-5f, 2f));
        }
    }
}
