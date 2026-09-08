using NUnit.Framework;
using VersusD.Gameplay.Bots;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// Con quien decide pelear un bot. Todo se mide en metros y gana el puntaje mas bajo, asi que
    /// cada preferencia se lee como "este rival se siente N metros mas cerca".
    /// </summary>
    public class BotTargetScoringTests
    {
        const float k_Tolerance = 0.001f;

        static float Score(float distance, bool isNpc = false, float health = 1f, int contested = 0,
            float npcInterest = 0.4f, float woundedBias = 0.35f)
        {
            return BotTargetScoring.Score(distance, isNpc, health, contested, npcInterest, woundedBias);
        }

        [Test]
        public void AtTheSameDistanceAPlayerBeatsAnNpc()
        {
            Assert.Less(Score(10f), Score(10f, isNpc: true));
        }

        [Test]
        public void ABotThatLovesNpcsStillPrefersThePlayer()
        {
            // Con NpcInterest 1 el imp deja de tener penalidad propia, pero el jugador conserva su
            // bonificacion: en un deathmatch matar un jugador vale cinco imps.
            Assert.Less(Score(10f, npcInterest: 1f), Score(10f, isNpc: true, npcInterest: 1f));
        }

        [Test]
        public void AnUninterestedBotWalksPastImpsItIsStandingNextTo()
        {
            // Imp a dos metros contra jugador a diez, con un bot al que los NPC no le importan.
            float imp = Score(2f, isNpc: true, npcInterest: 0f);
            float player = Score(10f);

            Assert.Less(player, imp);
        }

        [Test]
        public void AWoundedFoeIsWorthWalkingFurtherFor()
        {
            float wounded = Score(12f, health: 0.1f, woundedBias: 1f);
            float healthy = Score(10f, health: 1f, woundedBias: 1f);

            Assert.Less(wounded, healthy);
        }

        [Test]
        public void ABotWithNoTasteForFinishingIgnoresHowHurtTheTargetIs()
        {
            Assert.AreEqual(Score(10f, health: 1f, woundedBias: 0f),
                Score(10f, health: 0.05f, woundedBias: 0f), k_Tolerance);
        }

        [Test]
        public void EachBotAlreadyOnATargetPushesTheNextOneAway()
        {
            // Sin esto todos los bots eligen al mismo y el match se vuelve una patota: cuatro bots
            // poniendose de acuerdo por accidente. Un rival a 5 metros que ya tiene dos bots encima
            // tiene que perder contra uno solo a 20.
            float crowded = Score(5f, contested: 2);
            float alone = Score(20f);

            Assert.Less(alone, crowded);
        }

        [Test]
        public void TheCrowdPenaltyStillLosesToADramaticDifferenceInDistance()
        {
            // La penalidad desvia al bot, no le prohibe la pelea: si el amontonado esta muchisimo
            // mas cerca, sigue siendo la eleccion correcta.
            Assert.Less(Score(2f, contested: 1), Score(40f));
        }

        [Test]
        public void HealthFractionIsClampedAndSurvivesACharacterWithNoMaximum()
        {
            Assert.AreEqual(0.5f, BotTargetScoring.HealthFraction(50, 100), k_Tolerance);
            Assert.AreEqual(1f, BotTargetScoring.HealthFraction(150, 100), k_Tolerance);
            Assert.AreEqual(0f, BotTargetScoring.HealthFraction(-10, 100), k_Tolerance);
            Assert.AreEqual(1f, BotTargetScoring.HealthFraction(0, 0), k_Tolerance,
                "sin maximo declarado el candidato se trata como sano, no como muerto");
        }
    }
}
