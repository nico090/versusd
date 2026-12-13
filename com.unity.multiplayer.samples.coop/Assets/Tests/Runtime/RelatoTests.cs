using NUnit.Framework;
using VersusD.Gameplay.Configuration;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// La voz del juego: que ninguna semilla rompa la eleccion, que el feed nombre a los dos, que
    /// la racha se corte con el tiempo y que una sala sin nombre siga siendo unica.
    /// </summary>
    public class RelatoTests
    {
        [Test]
        public void CualquierSemillaEligeUnaFrase()
        {
            foreach (int seed in new[] { 0, 1, -1, int.MinValue, int.MaxValue, 12345 })
            {
                Assert.IsNotEmpty(Relato.Grito(seed));
                Assert.IsNotEmpty(Relato.Pick(Relato.ArranqueFutbol, seed));
            }
        }

        [Test]
        public void ElFeedNombraAlQueBajoYAlQueCayo()
        {
            for (int seed = 0; seed < Relato.Bajas.Length; seed++)
            {
                string line = Relato.Baja("Rulo", "Tano", seed);
                StringAssert.Contains("Rulo", line);
                StringAssert.Contains("Tano", line);
                Assert.Less(line.IndexOf("Rulo"), line.IndexOf("Tano"), "el que baja va primero");
            }
        }

        [Test]
        public void LaRachaSumaSiLaBajaEsSeguida()
        {
            Assert.AreEqual(1, Relato.SiguienteRacha(0, 0f, 10f));
            Assert.AreEqual(2, Relato.SiguienteRacha(1, 10f, 12f));
            Assert.AreEqual(3, Relato.SiguienteRacha(2, 12f, 12f + Relato.SegundosDeRacha));
        }

        [Test]
        public void LaRachaSeCortaSiPasaMuchoTiempo()
        {
            Assert.AreEqual(1, Relato.SiguienteRacha(4, 10f, 10f + Relato.SegundosDeRacha + 0.1f));
        }

        [Test]
        public void UnaBajaSolaNoSeGrita()
        {
            Assert.IsNull(Relato.Racha("Rulo", 1));
            StringAssert.Contains("DOBLETE", Relato.Racha("Rulo", 2));
            StringAssert.Contains("RULO", Relato.Racha("Rulo", 9));
        }

        [Test]
        public void LaSalaSinNombreLlevaBarrioYSufijo()
        {
            string name = Relato.NombreDeSala(3, 7, "K7Q2");

            StringAssert.EndsWith("· K7Q2", name);
            StringAssert.Contains(Relato.Barrios[7], name);
            Assert.LessOrEqual(name.Length, 64, "el master no acepta nombres de sala de mas de 64");
        }

        [Test]
        public void LaPantallaDeCargaNoMuestraNombresInternos()
        {
            foreach (var scene in new[] { "MainMenu", "CharSelect", "BossRoom", "PostGame" })
                Assert.AreNotEqual(scene, Relato.Escena(scene));

            // Lo que no conoce, y lo que ya tradujo, lo deja igual: no se pisa a si mismo.
            Assert.AreEqual("Otra", Relato.Escena("Otra"));
            string traducido = Relato.Escena("BossRoom");
            Assert.AreEqual(traducido, Relato.Escena(traducido));
        }

        [Test]
        public void NingunaSalaSinNombrePasaElLargoDelMaster()
        {
            for (int f = 0; f < Relato.FormatosDeSala.Length; f++)
            for (int b = 0; b < Relato.Barrios.Length; b++)
                Assert.LessOrEqual(Relato.NombreDeSala(f, b, "WWWW").Length, 64);
        }
    }
}
