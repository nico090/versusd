using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Donde reaparece un jugador: el punto de spawn que maximiza la distancia al enemigo vivo mas
    /// cercano, o sea el que menos expone al que acaba de morir. Funcion pura sobre posiciones para
    /// poder verificarla sin una escena; el mapeo de Transform a posicion lo hace quien la llama.
    /// </summary>
    public static class SpawnPointPicker
    {
        /// <summary>
        /// Indice del candidato mas seguro, o -1 si no hay ninguno. Con empate gana el primero, y
        /// sin oponentes vivos empatan todos: ahi la eleccion no la decide esta funcion.
        /// </summary>
        public static int PickSafest(IReadOnlyList<Vector3> candidates, IReadOnlyList<Vector3> livingOpponents)
        {
            int best = -1;
            float bestDistance = -1f;

            // Un loop plano alcanza y sobra: hay un puñado de puntos y un puñado de jugadores.
            for (int i = 0; i < candidates.Count; i++)
            {
                float nearestOpponent = float.MaxValue;
                for (int j = 0; j < livingOpponents.Count; j++)
                {
                    float distance = Vector3.Distance(candidates[i], livingOpponents[j]);
                    if (distance < nearestOpponent)
                    {
                        nearestOpponent = distance;
                    }
                }

                if (nearestOpponent > bestDistance)
                {
                    bestDistance = nearestOpponent;
                    best = i;
                }
            }

            return best;
        }
    }
}
