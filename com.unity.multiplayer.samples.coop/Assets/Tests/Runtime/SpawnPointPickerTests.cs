using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VersusD.Gameplay.GameState;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// Donde reaparece alguien que acaba de morir. Reaparecer al lado del que te mato es la peor
    /// forma de perder un match, asi que la eleccion tiene que maximizar la distancia al enemigo
    /// vivo mas cercano, no al promedio ni al centro del mapa.
    /// </summary>
    public class SpawnPointPickerTests
    {
        static List<Vector3> Line(params float[] xs)
        {
            var list = new List<Vector3>(xs.Length);
            foreach (var x in xs)
            {
                list.Add(new Vector3(x, 0f, 0f));
            }

            return list;
        }

        [Test]
        public void PicksTheFurthestPointFromTheOnlyOpponent()
        {
            int index = SpawnPointPicker.PickSafest(Line(0f, 10f, 40f), Line(2f));

            Assert.AreEqual(2, index);
        }

        [Test]
        public void MaximisesTheDistanceToTheNEARESTOpponentNotTheAverage()
        {
            // El punto en x=50 esta lejisimos de uno de los dos rivales, pero tiene al otro
            // encima; el de x=25 tiene a los dos a 25 metros. Gana el segundo: promediar aca
            // hacia aparecer justo al lado de alguien.
            int index = SpawnPointPicker.PickSafest(Line(25f, 50f), Line(0f, 51f));

            Assert.AreEqual(0, index);
        }

        [Test]
        public void IgnoresOpponentsFarFromEveryCandidate()
        {
            int index = SpawnPointPicker.PickSafest(Line(0f, 10f), Line(1f, 500f));

            Assert.AreEqual(1, index);
        }

        [Test]
        public void WithNobodyAliveEveryPointTiesAndTheFirstWins()
        {
            // Empatan todos, asi que la funcion no elige: devuelve el primero y quien la llama
            // decide si quiere sortear. Documentado porque el desempate es visible en una partida
            // en la que muere todo el mundo a la vez.
            int index = SpawnPointPicker.PickSafest(Line(0f, 10f, 40f), new List<Vector3>());

            Assert.AreEqual(0, index);
        }

        [Test]
        public void NoCandidatesMeansNoChoice()
        {
            Assert.AreEqual(-1, SpawnPointPicker.PickSafest(new List<Vector3>(), Line(0f)));
        }
    }
}
