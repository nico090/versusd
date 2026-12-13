using NUnit.Framework;
using VersusD.Gameplay.Configuration;

namespace VersusD.Tests.Runtime
{
    /// <summary>La ropa: se ve en todos los modos, pero solo mejora algo en la extraccion.</summary>
    public class WardrobeRulesTests
    {
        static Outfit Todo => new Outfit
        {
            Cabeza = Garment.GorroLana, Torso = Garment.CamperaRompeviento,
            Piernas = Garment.Jogging, Calzado = Garment.Botines,
        };

        [Test]
        public void FueraDeLaExtraccionNoDaNada()
        {
            foreach (var mode in new[] { GameMode.Deathmatch, GameMode.Football })
            {
                Assert.IsTrue(WardrobeRules.BonusFor(Todo, mode).IsNone, mode.ToString());
            }
        }

        [Test]
        public void EnLaExtraccionCadaPrendaSuma()
        {
            var bonus = WardrobeRules.BonusFor(Todo, GameMode.Extraction);
            Assert.Greater(bonus.MaxHp, 1f);
            Assert.Less(bonus.DamageTaken, 1f);
            Assert.Greater(bonus.Stamina, 1f);
            Assert.Greater(bonus.Speed, 1f);
            Assert.AreEqual(1f, bonus.ExtractTime);
        }

        [Test]
        public void SinRopaNoCambiaNada()
        {
            Assert.IsTrue(WardrobeRules.BonusFor(default, GameMode.Extraction).IsNone);
        }

        [Test]
        public void LasMejorasSonChicas()
        {
            // Es para siempre: ninguna prenda puede cambiar la pelea. El riesgo sigue en el bolso.
            foreach (var garment in WardrobeRules.All)
            {
                var b = WardrobeRules.Of(garment);
                foreach (var m in new[] { b.MaxHp, b.Speed, b.Stamina, b.DamageTaken, b.ExtractTime })
                {
                    Assert.LessOrEqual(System.Math.Abs(m - 1f), 0.2001f, garment.ToString());
                }

                Assert.IsFalse(b.IsNone, garment + " no hace nada");
            }
        }

        [Test]
        public void LosIdsDelMasterVanASuRanura()
        {
            var outfit = WardrobeRules.FromIds(new[] { "gorra_visera", "buzo_canguro", "", "ojotas" });
            Assert.AreEqual(Garment.GorraVisera, outfit.Cabeza);
            Assert.AreEqual(Garment.BuzoCanguro, outfit.Torso);
            Assert.AreEqual(Garment.None, outfit.Piernas);
            Assert.AreEqual(Garment.Ojotas, outfit.Calzado);
        }

        [Test]
        public void UnaPrendaEnLaRanuraEquivocadaSeDescarta()
        {
            var outfit = WardrobeRules.FromIds(new[] { "ojotas", "smoking", null, "gorro_lana" });
            Assert.IsTrue(outfit.IsEmpty);
            Assert.IsTrue(WardrobeRules.FromIds(null).IsEmpty);
        }

        [Test]
        public void LoQueReclamaUnClienteSeLimpia()
        {
            // Por relay el cliente manda su ropa: una prenda en otra ranura o que no existe se descarta.
            var reclamado = new Outfit
            {
                Cabeza = Garment.Ojotas, Torso = Garment.BuzoCanguro, Piernas = (Garment)200, Calzado = Garment.Botines,
            };
            var limpio = WardrobeRules.Sanitize(reclamado);
            Assert.AreEqual(Garment.None, limpio.Cabeza);
            Assert.AreEqual(Garment.BuzoCanguro, limpio.Torso);
            Assert.AreEqual(Garment.None, limpio.Piernas);
            Assert.AreEqual(Garment.Botines, limpio.Calzado);
        }

        [Test]
        public void LaRopaDeLosBotsVaEnSuRanura()
        {
            var random = new System.Random(7);
            for (int i = 0; i < 200; i++)
            {
                var outfit = WardrobeRules.Random(random);
                for (int s = 0; s < WardrobeRules.SlotCount; s++)
                {
                    var garment = outfit[(WardrobeSlot)s];
                    if (garment != Garment.None) Assert.AreEqual((WardrobeSlot)s, WardrobeRules.SlotOf(garment));
                }
            }
        }

        [Test]
        public void LaClaveDistingueCadaRanura()
        {
            var a = new Outfit { Cabeza = Garment.GorroLana };
            var b = new Outfit { Torso = Garment.GorroLana };
            Assert.AreNotEqual(a.Key, b.Key);
            Assert.AreEqual(Todo, Todo);
        }
    }
}
