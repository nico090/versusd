using NUnit.Framework;
using VersusD.Gameplay.VisualEffects;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// La ropa de futbolista que se pinta sobre el torso: pie, mano y cabeza mandan por hueso, y
    /// el resto sale de la altura y de la distancia al eje del cuerpo. Las medidas son las que se
    /// verificaron renderizando las cuatro mallas con la textura generada.
    /// </summary>
    public class KitZonesTests
    {
        const float k_Hips = 0.54f;

        static KitZone At(float height, float lateral = 0f, string bone = "Bone_Spine") =>
            KitZones.For(KitZones.FromBone(bone), height, k_Hips, lateral);

        [Test]
        public void PieManoYCabezaMandanPorHueso()
        {
            Assert.AreEqual(KitZone.Botin, At(0.15f, bone: "Bone_LeftFoot"));
            Assert.AreEqual(KitZone.Botin, At(0.02f, bone: "Bone_Toe 1"));
            Assert.AreEqual(KitZone.Piel, At(0.6f, bone: "Bone_RightHand"));
            Assert.AreEqual(KitZone.Piel, At(0.95f, bone: "Bone_Head"));
            Assert.AreEqual(KitZones.ByPosition, KitZones.FromBone("Bone_Spine"));
            Assert.AreEqual(KitZones.ByPosition, KitZones.FromBone(null));
        }

        [Test]
        public void ArribaDeLaCinturaEsCamisetaConHombrosYCuello()
        {
            Assert.AreEqual(KitZone.Camiseta, At(0.75f, lateral: 0.5f));
            Assert.AreEqual(KitZone.Manga, At(0.85f, lateral: 1.6f));
            Assert.AreEqual(KitZone.Manga, At(0.99f, lateral: 0.2f));
        }

        [Test]
        public void AbajoShortRodillaMediasYBotin()
        {
            Assert.AreEqual(KitZone.Short, At(0.5f, bone: "Bone_Hips"));
            Assert.AreEqual(KitZone.Short, At(0.42f, bone: "Bone_LeftUpLeg"));
            Assert.AreEqual(KitZone.Rodilla, At(0.36f, bone: "Bone_LeftLeg"));
            Assert.AreEqual(KitZone.Media, At(0.25f, bone: "Bone_LeftLeg"));
            Assert.AreEqual(KitZone.Botin, At(0.03f, bone: "Hueso"));
        }

        [Test]
        public void LaCinturaNoTomaLosHombros()
        {
            // Debajo de la cintura no hay mangas aunque el punto este lejos del eje.
            Assert.AreEqual(KitZone.Short, At(0.5f, lateral: 1.8f, bone: "Bone_Hips"));
        }
    }
}
