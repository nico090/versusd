using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameState;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// Las reglas del modo extraccion. Lo que importa que no se rompa: que solo cuente lo que se
    /// saca, que caer suelte todo, que el reloj final se lleve lo que quedo adentro, y que la
    /// partida no siga corriendo cuando ya no queda ningun humano.
    /// </summary>
    public class ExtractionLogicTests
    {
        static ScoreEntry Runner(int carried, int score = 0, bool bot = false,
            RaidStatus status = RaidStatus.InRaid)
        {
            return new ScoreEntry
            {
                PlayerName = bot ? "bot" : "humano",
                Carried = carried,
                Score = score,
                IsBot = bot,
                Status = status,
            };
        }

        // ── Levantar ──────────────────────────────────────────────────────────────────────────

        [Test]
        public void PicksUpTheNearestPileInsideTheRadius()
        {
            var loot = new List<LootState>
            {
                new LootState { Id = 1, Position = new Vector3(1.5f, 0f, 0f), Value = 10 },
                new LootState { Id = 2, Position = new Vector3(0.5f, 0f, 0f), Value = 20 },
                new LootState { Id = 3, Position = new Vector3(9f, 0f, 0f), Value = 30 },
            };

            Assert.AreEqual(1, ExtractionLogic.FindPickup(Vector3.zero, loot, 1.7f));
        }

        [Test]
        public void IgnoresHeightWhenPickingUp()
        {
            // El piso del NavMesh y el pivote del personaje nunca estan a la misma altura.
            var loot = new List<LootState> { new LootState { Position = new Vector3(0f, 3f, 1f) } };

            Assert.AreEqual(0, ExtractionLogic.FindPickup(Vector3.zero, loot, 1.7f));
        }

        [Test]
        public void NothingToPickUpOutsideTheRadius()
        {
            var loot = new List<LootState> { new LootState { Position = new Vector3(2f, 0f, 0f) } };

            Assert.AreEqual(-1, ExtractionLogic.FindPickup(Vector3.zero, loot, 1.7f));
        }

        [Test]
        public void ABotFindsTheNearestPileWithoutARadius()
        {
            var loot = new List<LootState>
            {
                new LootState { Position = new Vector3(30f, 0f, 0f) },
                new LootState { Position = new Vector3(0f, 0f, 12f) },
            };

            Assert.AreEqual(1, ExtractionLogic.FindNearestLoot(Vector3.zero, loot));
            Assert.AreEqual(-1, ExtractionLogic.FindNearestLoot(Vector3.zero, new List<LootState>()));
        }

        // ── Salidas ───────────────────────────────────────────────────────────────────────────

        static ZoneState Exit(float x, double expiresAt, ZoneKind kind = ZoneKind.Extraction) =>
            new ZoneState { Kind = kind, Position = new Vector3(x, 0f, 0f), Radius = 3f, ExpiresAt = expiresAt };

        [Test]
        public void TheNearestOpenExitIgnoresClosedExitsAndOtherZones()
        {
            var zones = new List<ZoneState>
            {
                Exit(2f, expiresAt: 5.0),                           // cerrada
                Exit(4f, expiresAt: 100.0, kind: ZoneKind.Heal),    // no es una salida
                Exit(20f, expiresAt: 100.0),
                Exit(-30f, expiresAt: 100.0),
            };

            Assert.AreEqual(2, ExtractionLogic.FindOpenExit(Vector3.zero, zones, now: 10.0));
        }

        [Test]
        public void StandingInAClosedExitDoesNotCount()
        {
            var zones = new List<ZoneState> { Exit(0f, expiresAt: 5.0) };

            Assert.IsFalse(ExtractionLogic.IsInsideOpenExit(Vector3.zero, zones, now: 10.0));
            Assert.IsTrue(ExtractionLogic.IsInsideOpenExit(Vector3.zero, zones, now: 1.0));
        }

        [Test]
        public void ProgressIsSentAsAPercentage()
        {
            Assert.AreEqual(0, ExtractionLogic.ProgressPercent(0f, 5f));
            Assert.AreEqual(50, ExtractionLogic.ProgressPercent(2.5f, 5f));
            Assert.AreEqual(100, ExtractionLogic.ProgressPercent(9f, 5f));
        }

        // ── Salir ─────────────────────────────────────────────────────────────────────────────

        [Test]
        public void ExtractionCompletesAfterTheRequiredTimeInside()
        {
            float progress = 0f;
            bool done = false;
            for (int i = 0; i < 25 && !done; i++)
            {
                done = ExtractionLogic.AdvanceExtraction(ref progress, true, false, 0.2f, 5f);
            }

            Assert.IsTrue(done);
            Assert.AreEqual(5f, progress, 1e-4f);
        }

        [Test]
        public void LeavingTheExitResetsTheClock()
        {
            float progress = 4f;
            ExtractionLogic.AdvanceExtraction(ref progress, false, false, 0.2f, 5f);

            Assert.AreEqual(0f, progress);
        }

        [Test]
        public void TakingAHitResetsTheClock()
        {
            // Si no, una salida se aguanta comiendo golpes, y escapar deja de ser un riesgo.
            float progress = 4.9f;
            bool done = ExtractionLogic.AdvanceExtraction(ref progress, true, true, 0.2f, 5f);

            Assert.IsFalse(done);
            Assert.AreEqual(0f, progress);
        }

        [Test]
        public void ExtractingBanksWhatYouCarry()
        {
            var entry = Runner(carried: 350, score: 0);
            ExtractionLogic.ResolveExtracted(ref entry);

            Assert.AreEqual(350, entry.Score);
            Assert.AreEqual(0, entry.Carried);
            Assert.AreEqual(RaidStatus.Extracted, entry.Status);
        }

        [Test]
        public void CannotExtractTwice()
        {
            var entry = Runner(carried: 0, score: 350, status: RaidStatus.Extracted);
            entry.Carried = 100;
            ExtractionLogic.ResolveExtracted(ref entry);

            Assert.AreEqual(350, entry.Score);
        }

        // ── Caer y el final ───────────────────────────────────────────────────────────────────

        [Test]
        public void GoingDownDropsEverythingCarried()
        {
            var entry = Runner(carried: 220);
            int dropped = ExtractionLogic.ResolveDown(ref entry);

            Assert.AreEqual(220, dropped);
            Assert.AreEqual(0, entry.Carried);
            Assert.AreEqual(0, entry.Score);
            Assert.AreEqual(RaidStatus.Down, entry.Status);
        }

        [Test]
        public void AnExtractedPlayerDropsNothing()
        {
            // El personaje de alguien que ya salio sigue en el mundo; si algo lo llegara a
            // tumbar, no puede soltar un bolso con plata que ya esta asegurada.
            var entry = Runner(carried: 0, score: 400, status: RaidStatus.Extracted);
            int dropped = ExtractionLogic.ResolveDown(ref entry);

            Assert.AreEqual(0, dropped);
            Assert.AreEqual(RaidStatus.Extracted, entry.Status);
            Assert.AreEqual(400, entry.Score);
        }

        [Test]
        public void TheClockTakesEverythingFromWhoeverIsStillInside()
        {
            var inside = ExtractionLogic.ResolveAtTimeout(Runner(carried: 500));
            var outside = ExtractionLogic.ResolveAtTimeout(Runner(carried: 0, score: 300, status: RaidStatus.Extracted));

            Assert.AreEqual(RaidStatus.Caught, inside.Status);
            Assert.AreEqual(0, inside.Carried);
            Assert.AreEqual(0, inside.Score);
            Assert.AreEqual(300, outside.Score);
            Assert.AreEqual(RaidStatus.Extracted, outside.Status);
        }

        [Test]
        public void RaidEndsWhenNoHumanIsLeftInside()
        {
            var entries = new List<ScoreEntry>
            {
                Runner(0, status: RaidStatus.Down),
                Runner(0, score: 200, status: RaidStatus.Extracted),
                Runner(300, bot: true),
            };

            Assert.IsTrue(ExtractionLogic.ShouldEndRaid(entries));
        }

        [Test]
        public void RaidGoesOnWhileAHumanIsInside()
        {
            var entries = new List<ScoreEntry>
            {
                Runner(0, status: RaidStatus.Down),
                Runner(50),
            };

            Assert.IsFalse(ExtractionLogic.ShouldEndRaid(entries));
        }

        [Test]
        public void ADeathmatchRowNeverEndsTheRaid()
        {
            // RaidStatus.None es deathmatch: si alguna vez se mezclara, no tiene que cortar nada
            // por que un humano "no esta adentro".
            var entries = new List<ScoreEntry> { Runner(0, status: RaidStatus.None), Runner(0) };

            Assert.IsFalse(ExtractionLogic.ShouldEndRaid(entries));
        }

        // ── Bots ──────────────────────────────────────────────────────────────────────────────

        [Test]
        public void BotKeepsLootingWithNoExitOpen()
        {
            Assert.AreEqual(BotRaidGoal.Loot, ExtractionLogic.DecideBotGoal(9999, 10f, false, 300));
        }

        [Test]
        public void BotLeavesOnceGreedIsMet()
        {
            Assert.AreEqual(BotRaidGoal.Extract, ExtractionLogic.DecideBotGoal(300, 400f, true, 300));
            Assert.AreEqual(BotRaidGoal.Loot, ExtractionLogic.DecideBotGoal(299, 400f, true, 300));
        }

        [Test]
        public void BotLeavesWhenThePoliceArriveIfCarryingAnything()
        {
            Assert.AreEqual(BotRaidGoal.Extract,
                ExtractionLogic.DecideBotGoal(1, ExtractionRules.PoliceThreshold, true, 1000));
        }

        // ── Botin ─────────────────────────────────────────────────────────────────────────────

        [Test]
        public void RolledLootNeverIncludesTheCaposTrapoOrABag()
        {
            // El trapo solo lo suelta el Capo y el bolso solo un caido; tirarlos al azar
            // romperia los dos.
            for (float roll = 0f; roll < 1f; roll += 0.01f)
            {
                var kind = ExtractionRules.RollKind(roll);
                Assert.AreNotEqual(LootKind.Trapo, kind);
                Assert.AreNotEqual(LootKind.Bolso, kind);
            }
        }

        [Test]
        public void RolledValueStaysWithinTwentyPercent()
        {
            int baseValue = ExtractionRules.BaseValue(LootKind.Bombo);
            Assert.GreaterOrEqual(ExtractionRules.RollValue(LootKind.Bombo, 0f), Mathf.RoundToInt(baseValue * 0.8f));
            Assert.LessOrEqual(ExtractionRules.RollValue(LootKind.Bombo, 1f), Mathf.RoundToInt(baseValue * 1.2f));
        }

        [Test]
        public void MoneyIsFormattedTheArgentineWay()
        {
            Assert.AreEqual("$0", ExtractionRules.FormatMoney(0));
            Assert.AreEqual("$950", ExtractionRules.FormatMoney(950));
            Assert.AreEqual("$1.250", ExtractionRules.FormatMoney(1250));
            Assert.AreEqual("$1.000.000", ExtractionRules.FormatMoney(1000000));
        }

        [Test]
        public void EveryPlayerNumberGetsABarra()
        {
            for (int p = -3; p < 20; p++)
            {
                Assert.IsNotNull(ClubColors.ForPlayerNumber(p).Name);
            }

            Assert.AreEqual(ClubColors.ForPlayerNumber(0).Name, ClubColors.ForPlayerNumber(ClubColors.All.Length).Name);
        }
    }
}
