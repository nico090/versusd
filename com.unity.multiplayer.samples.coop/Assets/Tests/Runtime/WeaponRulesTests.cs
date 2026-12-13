using NUnit.Framework;
using VersusD.Gameplay.Configuration;

namespace VersusD.Tests.Runtime
{
    /// <summary>Las armas de fuego: solo en la extraccion, con municion, y sin pegar mas que el puesto.</summary>
    public class WeaponRulesTests
    {
        [Test]
        public void SoloExistenEnLaExtraccion()
        {
            Assert.IsTrue(WeaponRules.Allowed(GameMode.Extraction));
            Assert.IsFalse(WeaponRules.Allowed(GameMode.Deathmatch));
            Assert.IsFalse(WeaponRules.Allowed(GameMode.Football));
        }

        [Test]
        public void CadaImpactoPegaMenosQueElAtaqueBasico()
        {
            // La ventaja del arma es el alcance, no el daño (docs/plans/TIENDA-EXTRACCION.md).
            foreach (var weapon in WeaponRules.All)
            {
                Assert.Less(WeaponRules.Damage(weapon), WeaponRules.WeakestBasicAttack, weapon.ToString());
            }
        }

        [Test]
        public void PeganDeMasLejosQueUnGolpe()
        {
            foreach (var weapon in WeaponRules.All)
            {
                Assert.Greater(WeaponRules.Range(weapon), 2f, weapon.ToString());
            }
        }

        [Test]
        public void LaMunicionEsLaDelKiosco()
        {
            // Los mismos numeros que dice la descripcion del master server.
            Assert.AreEqual(12, WeaponRules.Ammo(Weapon.Revolver));
            Assert.AreEqual(6, WeaponRules.Ammo(Weapon.Escopeta));
            Assert.AreEqual(3, WeaponRules.Ammo(Weapon.Bengalero));
            Assert.AreEqual(0, WeaponRules.Ammo(Weapon.None));
        }

        [Test]
        public void ElCargadorEntraEnUnByte()
        {
            foreach (var weapon in WeaponRules.All)
            {
                Assert.LessOrEqual(WeaponRules.Ammo(weapon), byte.MaxValue, weapon.ToString());
                Assert.Greater(WeaponRules.ReuseSeconds(weapon), 0f, weapon.ToString());
            }
        }

        [Test]
        public void ElAbanicoEsSimetricoYAbreLoQueDice()
        {
            Assert.AreEqual(-WeaponRules.SpreadDegrees / 2f, WeaponRules.PelletAngle(0), 0.001f);
            Assert.AreEqual(WeaponRules.SpreadDegrees / 2f, WeaponRules.PelletAngle(WeaponRules.Pellets - 1), 0.001f);
            for (int i = 0; i < WeaponRules.Pellets; i++)
            {
                Assert.AreEqual(-WeaponRules.PelletAngle(i), WeaponRules.PelletAngle(WeaponRules.Pellets - 1 - i), 0.001f);
            }
        }

        [Test]
        public void LosIdsDelMaster()
        {
            Assert.AreEqual(Weapon.Revolver, WeaponRules.FromId("revolver"));
            Assert.AreEqual(Weapon.Escopeta, WeaponRules.FromId("escopeta"));
            Assert.AreEqual(Weapon.Bengalero, WeaponRules.FromId("bengalero"));
            Assert.AreEqual(Weapon.None, WeaponRules.FromId(""));
            Assert.AreEqual(Weapon.None, WeaponRules.FromId(null));
            Assert.AreEqual(Weapon.None, WeaponRules.FromId("bazooka"));
        }

        [Test]
        public void LaBengalaTardaLoQueTardaEnLlegar()
        {
            Assert.AreEqual(0f, WeaponRules.FlareTravelSeconds(0f));
            Assert.AreEqual(1f, WeaponRules.FlareTravelSeconds(WeaponRules.FlareSpeed), 0.001f);
        }

        [Test]
        public void LosBotsLlevanArmaAVecesYNuncaUnaQueNoExiste()
        {
            var random = new System.Random(3);
            int armed = 0;
            for (int i = 0; i < 600; i++)
            {
                var weapon = WeaponRules.Random(random);
                if (weapon == Weapon.None) continue;
                armed++;
                Assert.Contains(weapon, WeaponRules.All);
            }

            Assert.Greater(armed, 200);
            Assert.Less(armed, 400);
        }
    
        [Test]
        public void QuietoLaMiraEsExactaYMoviendoseNo()
        {
            Assert.AreEqual(0f, WeaponRules.Spread(false));
            Assert.Greater(WeaponRules.Spread(true), 0f);
        }

        [Test]
        public void ElTiroConservaLaInclinacionPeroConTope()
        {
            var flat = UnityEngine.Vector3.forward;
            var down = new UnityEngine.Vector3(0f, -1f, 1f).normalized; // 45 para abajo
            var dir = WeaponRules.WithPitch(flat, down);
            Assert.AreEqual(-45f, UnityEngine.Mathf.Asin(dir.y) * UnityEngine.Mathf.Rad2Deg, 0.01f);

            var straightUp = WeaponRules.WithPitch(flat, UnityEngine.Vector3.up);
            Assert.AreEqual(WeaponRules.MaxPitchDegrees, UnityEngine.Mathf.Asin(straightUp.y) * UnityEngine.Mathf.Rad2Deg, 0.01f);
            Assert.Greater(straightUp.z, 0f, "apuntando arriba de todo, sigue saliendo para adelante");

            Assert.AreEqual(flat, WeaponRules.WithPitch(flat, UnityEngine.Vector3.zero));
        }
    }
}
