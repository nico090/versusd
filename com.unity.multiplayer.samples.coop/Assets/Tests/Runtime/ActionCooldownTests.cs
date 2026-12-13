using NUnit.Framework;
using VersusD.Gameplay.Actions;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// Los pisos de cooldown y de duracion que aplica <see cref="ServerActionPlayer"/>.
    /// </summary>
    /// <remarks>
    /// Existen porque los valores de los .asset no llegan confiablemente al build del servidor
    /// dedicado —Unity sirve su copia cacheada del proyecto abierto—, asi que el balance vive en
    /// codigo. Un poder que vuelve al instante es el peor modo de falla posible para eso, y estos
    /// tests son la unica forma de verificarlo sin levantar una partida.
    /// </remarks>
    public class ActionCooldownTests
    {
        const float k_Tolerance = 0.001f;

        static ActionConfig Config(ActionLogic logic, float reuse = 0f, float duration = 0f,
            bool isFriendly = false)
        {
            return new ActionConfig
            {
                Logic = logic,
                ReuseTimeSeconds = reuse,
                DurationSeconds = duration,
                IsFriendly = isFriendly,
            };
        }

        static float Reuse(ActionConfig config, CharacterTypeEnum type = CharacterTypeEnum.Mage,
            bool isNpc = false)
        {
            return ServerActionPlayer.GetEffectiveReuseTime(config, isNpc, type);
        }

        // ── Cooldowns ─────────────────────────────────────────────────────────────────────────

        [Test]
        public void SelfHealCannotBeSpammedEvenThoughItsAssetSaysZero()
        {
            // El unico Melee amistoso es el Toque Sanador del mago. Con el asset en 0 era HP
            // infinita.
            float reuse = Reuse(Config(ActionLogic.Melee, reuse: 0f, isFriendly: true));

            Assert.GreaterOrEqual(reuse, 10f);
        }

        [Test]
        public void AnOffensiveMeleeKeepsItsOwnQuickCooldown()
        {
            // El piso del autocuracion no puede alcanzar al ataque basico, que es Melee tambien.
            Assert.AreEqual(0.5f * HeroBalance.Tempo, Reuse(Config(ActionLogic.Melee, reuse: 0.5f)), k_Tolerance);
        }

        [Test]
        public void StealthGetsAFullCooldownSoItIsOnePerFight()
        {
            Assert.AreEqual(8f, Reuse(Config(ActionLogic.StealthMode), CharacterTypeEnum.Rogue), k_Tolerance);
        }

        [Test]
        public void TheTankShieldCannotBePermanent()
        {
            // Enviado con 1.2s contra un efecto de 5s, o sea reduccion de daño permanente.
            float reuse = Reuse(Config(ActionLogic.ChargedShield, reuse: 1.2f), CharacterTypeEnum.Tank);

            Assert.AreEqual(8f, reuse, k_Tolerance);
        }

        [Test]
        public void TheThreeAddedPowersHaveTheirOwnFloors()
        {
            Assert.AreEqual(5.5f, Reuse(Config(ActionLogic.SpinAttack), CharacterTypeEnum.Rogue), k_Tolerance);
            Assert.AreEqual(8f, Reuse(Config(ActionLogic.MeteorStrike)), k_Tolerance);
            Assert.AreEqual(10f, Reuse(Config(ActionLogic.FrostNova), CharacterTypeEnum.Tank), k_Tolerance);
        }

        [Test]
        public void AFloorIsAFloorNotAValue()
        {
            // Si el asset pide mas que el piso, manda el asset.
            Assert.AreEqual(30f * HeroBalance.Tempo, Reuse(Config(ActionLogic.StealthMode, reuse: 30f), CharacterTypeEnum.Rogue),
                k_Tolerance);
        }

        [Test]
        public void MonsterCooldownsAreTheirOwnBusiness()
        {
            // Los pisos son balance PvP entre heroes; un monstruo usa lo que dice su asset.
            Assert.AreEqual(0f, Reuse(Config(ActionLogic.StealthMode), CharacterTypeEnum.Imp, isNpc: true),
                k_Tolerance);
        }

        // ── Duraciones ────────────────────────────────────────────────────────────────────────

        [Test]
        public void StealthCannotLastForever()
        {
            // DurationSeconds 0 es el centinela de "indefinido": el picaro se quedaba invisible
            // hasta que decidiera atacar.
            Assert.AreEqual(8f, ServerActionPlayer.GetEffectiveDuration(
                Config(ActionLogic.StealthMode, duration: 0f), isNpc: false), k_Tolerance);

            Assert.AreEqual(3f, ServerActionPlayer.GetEffectiveDuration(
                Config(ActionLogic.StealthMode, duration: 3f), isNpc: false), k_Tolerance);

            Assert.AreEqual(8f, ServerActionPlayer.GetEffectiveDuration(
                Config(ActionLogic.StealthMode, duration: 20f), isNpc: false), k_Tolerance);
        }

        [Test]
        public void TheMeteorOutlivesItsOwnFall()
        {
            // Si la accion muere antes que la caida, la roca desaparece y el impacto no llega.
            Assert.GreaterOrEqual(ServerActionPlayer.GetEffectiveDuration(
                Config(ActionLogic.MeteorStrike, duration: 1f), isNpc: false), 1.9f);
        }

        [Test]
        public void IndefiniteStaysIndefiniteForEverythingElse()
        {
            Assert.AreEqual(0f, ServerActionPlayer.GetEffectiveDuration(
                Config(ActionLogic.Melee), isNpc: false), k_Tolerance);
        }

        // ── El cooldown que sobrevive a la cancelacion ────────────────────────────────────────

        [Test]
        public void OnlyStealthKeepsItsCooldownWhenCancelled()
        {
            // El sigilo termina siendo cancelado —eso es lo que hace atacar desde el—, asi que
            // bajo la regla normal su cooldown se borraba siempre y el piso no aplicaba nunca.
            Assert.IsTrue(HeroBalance.KeepsCooldownOnCancel(ActionLogic.StealthMode));
            Assert.IsFalse(HeroBalance.KeepsCooldownOnCancel(ActionLogic.Melee));
            Assert.IsFalse(HeroBalance.KeepsCooldownOnCancel(ActionLogic.ChargedShield));
        }
    }
}
