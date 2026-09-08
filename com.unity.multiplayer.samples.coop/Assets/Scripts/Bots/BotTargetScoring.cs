using UnityEngine;

namespace VersusD.Gameplay.Bots
{
    /// <summary>
    /// Como un bot decide con quien pelear. Todo se expresa en metros —"este rival se siente N
    /// metros mas cerca"— asi que distancia, tipo de objetivo y gusto por rematar heridos quedan en
    /// una sola escala comparable, y gana el puntaje mas bajo.
    /// </summary>
    /// <remarks>
    /// Aparte de <see cref="BotBrain"/> porque es la unica parte de la decision que no necesita ni
    /// escena ni physics: se puede verificar a mano que un jugador le gana a un imp a la misma
    /// distancia, y que el tercer bot que va al mismo rival se va a buscar otra pelea.
    /// </remarks>
    public static class BotTargetScoring
    {
        /// <summary>
        /// Cuantos "metros" de preferencia vale un jugador sobre un NPC a la misma distancia: en un
        /// deathmatch matar un jugador vale cinco imps, y los imps estan por todos lados.
        /// </summary>
        public const float PlayerPreferenceMetres = 12f;

        /// <summary>
        /// Cuanto mas cerca se siente un rival muy herido para un bot al que le gusta rematar.
        /// </summary>
        public const float WoundedPreferenceMetres = 14f;

        /// <summary>
        /// Cuanto mas lejos se siente un rival por cada <i>otro</i> bot que ya lo esta peleando.
        /// Que te salte encima el lobby entero es lo que hace injugable un match, y pasa solo: todos
        /// los bots puntuan igual, asi que convergen en el mas conveniente. Esta penalidad alcanza
        /// para que el segundo bot se busque su propia pelea salvo que el rival amontonado este
        /// dramaticamente mas cerca.
        /// </summary>
        public const float ContestedTargetMetres = 16f;

        /// <summary>Fraccion de vida del candidato; 1 cuando no declara maximo.</summary>
        public static float HealthFraction(int hitPoints, int maxHitPoints)
        {
            return maxHitPoints > 0 ? Mathf.Clamp01((float)hitPoints / maxHitPoints) : 1f;
        }

        /// <summary>
        /// Puntaje de un candidato. Menos es mejor.
        /// </summary>
        /// <param name="distance">Distancia real en metros.</param>
        /// <param name="isNpc">Si el candidato es un imp o similar en vez de un jugador.</param>
        /// <param name="healthFraction">Vida del candidato, de 0 a 1.</param>
        /// <param name="botsAlreadyTargeting">Otros bots que ya lo tienen de objetivo.</param>
        /// <param name="npcInterest">Cuanto le interesan los NPC a este bot, de 0 a 1.</param>
        /// <param name="woundedBias">Cuanto le gusta rematar heridos, de 0 a 1.</param>
        public static float Score(float distance, bool isNpc, float healthFraction, int botsAlreadyTargeting,
            float npcInterest, float woundedBias)
        {
            float score = distance;

            // Un bot desinteresado pasa de largo por los imps; uno interesado los trata como una
            // fuente legitima de puntos.
            score += isNpc
                ? PlayerPreferenceMetres * (1f - npcInterest)
                : -PlayerPreferenceMetres;

            score -= (1f - healthFraction) * WoundedPreferenceMetres * woundedBias;
            score += ContestedTargetMetres * botsAlreadyTargeting;

            return score;
        }
    }
}
