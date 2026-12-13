using NUnit.Framework;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character;

namespace VersusD.Tests.Runtime
{
    /// <summary>Correr y saltar: el aguante se acaba, vuelve, y no da tironcitos al quedarse sin aire.</summary>
    public class MovementRulesTests
    {
        const float k_Step = 0.02f;

        /// <summary>Corre hasta quedarse sin aire y devuelve cuantos segundos aguanto.</summary>
        static float SecondsUntilEmpty(CharacterTypeEnum type)
        {
            var stamina = Stamina.Full;
            float now = 0f;
            while (stamina.Tick(true, true, k_Step, now, MovementRules.StaminaSeconds(type)))
            {
                now += k_Step;
                if (now > 60f) Assert.Fail("El aguante no se acaba nunca");
            }

            return now;
        }

        [Test]
        public void ElAguanteDuraLoQueDiceElPuesto()
        {
            foreach (var type in new[] { CharacterTypeEnum.Tank, CharacterTypeEnum.Archer, CharacterTypeEnum.Mage, CharacterTypeEnum.Rogue })
            {
                Assert.AreEqual(MovementRules.StaminaSeconds(type), SecondsUntilEmpty(type), 0.05f, type.ToString());
            }
        }

        [Test]
        public void SeCansanRapidoYNoTodosIgual()
        {
            Assert.Less(MovementRules.StaminaSeconds(CharacterTypeEnum.Tank), MovementRules.StaminaSeconds(CharacterTypeEnum.Rogue));
            foreach (var type in new[] { CharacterTypeEnum.Tank, CharacterTypeEnum.Archer, CharacterTypeEnum.Mage, CharacterTypeEnum.Rogue })
            {
                Assert.LessOrEqual(MovementRules.StaminaSeconds(type), 4f, type.ToString());
            }
        }

        [Test]
        public void QuietoNoGastaAguante()
        {
            var stamina = Stamina.Full;
            Assert.IsFalse(stamina.Tick(true, false, 1f, 0f, 2f));
            Assert.AreEqual(1f, stamina.Value);
        }

        [Test]
        public void SinAireNoVuelveACorrerHastaRecuperarse()
        {
            var stamina = new Stamina { Value = 0f, Exhausted = true };
            float now = 0f;
            // Apenas entra un poco de aire no alcanza: tiene que llegar al umbral.
            bool sprinting = false;
            for (int i = 0; i < 500 && !sprinting; i++)
            {
                now += k_Step;
                float before = stamina.Value;
                sprinting = stamina.Tick(true, true, k_Step, now, 2f);
                if (sprinting) Assert.GreaterOrEqual(before, MovementRules.RecoverThreshold);
            }

            Assert.IsTrue(sprinting, "Despues de recuperarse tiene que poder volver a correr");
        }

        [Test]
        public void ElAguanteVuelveDespuesDeLaPausa()
        {
            var stamina = new Stamina { Value = 0.5f, RestUntil = 1f };
            stamina.Tick(false, true, 0.5f, 0.5f, 2f);
            Assert.AreEqual(0.5f, stamina.Value, 0.0001f, "Antes de la pausa no vuelve");
            stamina.Tick(false, true, 0.5f, 1.5f, 2f);
            Assert.Greater(stamina.Value, 0.5f);
        }

        [Test]
        public void ElSaltoDeVerdadLlegaALaAlturaYDuraLoMismo()
        {
            // El servidor integra la caida a 50 Hz: tiene que ser el mismo salto que se dibujaba.
            const float dt = 0.02f;
            float vy = MovementRules.JumpVelocity, y = 0f, top = 0f, t = 0f;
            do
            {
                y += MovementRules.FallStep(ref vy, dt);
                t += dt;
                top = System.Math.Max(top, y);
            }
            while (y > 0f && t < 3f);

            Assert.AreEqual(MovementRules.JumpHeight, top, 0.05f);
            Assert.AreEqual(MovementRules.JumpDuration, t, 0.03f);
        }

        [Test]
        public void SeSubeAUnaCajaPeroNoAUnContenedor()
        {
            // Las cajas (1,3 m), los barriles y los palets (1,1 m) y los autos (1,5 m) se suben
            // de un salto; un contenedor (2,6 m), no.
            Assert.Greater(MovementRules.MaxClimbHeight, 1.5f);
            Assert.Less(MovementRules.MaxClimbHeight, 2.6f);
            Assert.Less(MovementRules.StepHeight, 0.8f, "un bolardo no se sube caminando");
        }

        [Test]
        public void ElSaltoEsUnArcoQueArrancaYTerminaEnElPiso()
        {
            Assert.AreEqual(0f, MovementRules.JumpHeightAt(0f));
            Assert.AreEqual(0f, MovementRules.JumpHeightAt(MovementRules.JumpDuration));
            Assert.AreEqual(MovementRules.JumpHeight, MovementRules.JumpHeightAt(MovementRules.JumpDuration / 2f), 0.0001f);
        }
    }
}
