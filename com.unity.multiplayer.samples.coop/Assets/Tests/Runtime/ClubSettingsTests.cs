using NUnit.Framework;
using VersusD.Gameplay.Configuration;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// La eleccion de equipo: quien eligio juega con el suyo, quien no con el de su numero, y un
    /// indice que manda un cliente fuera de rango no se guarda.
    /// </summary>
    public class ClubSettingsTests
    {
        [Test]
        public void APlayerWhoChoseKeepsTheirClub()
        {
            ClubSettings.Set("jugador-eligio", 5);

            Assert.AreEqual(5, ClubSettings.For("jugador-eligio", playerNumber: 0));
        }

        [Test]
        public void APlayerWhoDidNotChooseGetsTheClubOfTheirNumber()
        {
            Assert.AreEqual(ClubColors.DefaultFor(3), ClubSettings.For("nunca-eligio", playerNumber: 3));
            Assert.AreEqual(ClubColors.DefaultFor(3), ClubSettings.For(null, playerNumber: 3));
        }

        [Test]
        public void AnOutOfRangeClubIsIgnored()
        {
            ClubSettings.Set("tramposo", 200);
            ClubSettings.Set("tramposo", -1);

            Assert.AreEqual(ClubColors.DefaultFor(1), ClubSettings.For("tramposo", playerNumber: 1));
        }

        [Test]
        public void ClubIndicesAlwaysWrapIntoTheList()
        {
            Assert.AreEqual(ClubColors.All[0].Name, ClubColors.At(ClubColors.All.Length).Name);
            Assert.AreEqual(ClubColors.All[ClubColors.All.Length - 1].Name, ClubColors.At(-1).Name);
        }
    }
}
