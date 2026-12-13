using System.Collections.Generic;
using UnityEngine;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Que esta buscando un bot dentro de una incursion. Pelear no es un objetivo: eso lo decide
    /// el cerebro de siempre cuando tiene a alguien a tiro.
    /// </summary>
    public enum BotRaidGoal : byte
    {
        /// <summary>Recorrer la cancha juntando botin.</summary>
        Loot = 0,

        /// <summary>Ir a la salida abierta mas cercana y aguantar adentro.</summary>
        Extract = 1,
    }

    /// <summary>
    /// Las reglas del modo extraccion, como funciones puras: sin mundo, sin red y sin reloj propio.
    /// </summary>
    /// <remarks>
    /// <para>Lo que necesita posiciones reales, personajes y SyncList vive en
    /// <see cref="ServerExtractionDirector"/>; aca queda la parte que decide, que es la que tiene
    /// tests (<c>ExtractionLogicTests</c>) y la que corre <c>Tools/run-tests.ps1</c> sin Unity.</para>
    ///
    /// <para>Las listas entran como <see cref="IReadOnlyList{T}"/> para aceptar igual un
    /// <c>SyncList</c> de Mirror que una <see cref="List{T}"/> de un test.</para>
    /// </remarks>
    public static class ExtractionLogic
    {
        /// <summary>
        /// En que sector del puerto aparece una pila nueva, a partir de un numero en [0, 1). El
        /// galpon del Capo tiene mas chance que los demas: es donde vale la pena meterse.
        /// </summary>
        public static ArenaLayout.PortSector PickLootSector(float roll)
        {
            roll = UnityEngine.Mathf.Clamp01(roll);
            if (roll < 0.24f) return ArenaLayout.PortSector.Capo;
            if (roll < 0.43f) return ArenaLayout.PortSector.Muelle;
            if (roll < 0.62f) return ArenaLayout.PortSector.Contenedores;
            if (roll < 0.81f) return ArenaLayout.PortSector.Galpones;
            return ArenaLayout.PortSector.Playon;
        }

        /// <summary>
        /// El numero con que se elige el tipo de botin, corrido hacia lo caro si cae en el galpon
        /// del Capo: ahi no hay fajos sueltos, hay camisetas y bombos.
        /// </summary>
        public static float SectorKindRoll(ArenaLayout.PortSector sector, float roll) =>
            sector == ArenaLayout.PortSector.Capo ? 0.45f + 0.55f * UnityEngine.Mathf.Clamp01(roll) : roll;

        /// <summary>
        /// Margen para dar por cumplido el tiempo de salida. Sumar 0.2f veinticinco veces no da
        /// exactamente 5 en float, y sin margen la salida podria tardar un tick de mas.
        /// </summary>
        const float k_Epsilon = 1e-4f;

        // ── Geometria ─────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Distancia al cuadrado en el plano, sin la altura: el piso del NavMesh y el pivote del
        /// personaje nunca estan a la misma Y.
        /// </summary>
        public static float FlatSqrDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        /// <summary>
        /// Indice de la pila mas cercana dentro de <paramref name="radius"/>, o -1 si no hay ninguna.
        /// </summary>
        public static int FindPickup(Vector3 position, IReadOnlyList<LootState> loot, float radius)
        {
            if (loot == null) return -1;

            float best = radius * radius;
            int bestIndex = -1;
            for (int i = 0; i < loot.Count; i++)
            {
                float d = FlatSqrDistance(position, loot[i].Position);
                if (d <= best)
                {
                    best = d;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        /// <summary>
        /// Indice de la pila mas cercana sin limite de distancia, o -1 si el piso esta vacio. Es
        /// a donde camina un bot que esta juntando.
        /// </summary>
        public static int FindNearestLoot(Vector3 position, IReadOnlyList<LootState> loot)
        {
            return FindPickup(position, loot, float.MaxValue / 4f);
        }

        /// <summary>True si la posicion esta adentro de alguna salida que siga abierta.</summary>
        public static bool IsInsideOpenExit(Vector3 position, IReadOnlyList<ZoneState> zones, double now)
        {
            return FindOpenExit(position, zones, now, insideOnly: true) >= 0;
        }

        /// <summary>
        /// Indice de la salida abierta mas cercana, o -1 si no hay ninguna abierta. Con
        /// <paramref name="insideOnly"/>, solo cuenta una que contenga a la posicion.
        /// </summary>
        public static int FindOpenExit(Vector3 position, IReadOnlyList<ZoneState> zones, double now,
            bool insideOnly = false)
        {
            if (zones == null) return -1;

            float best = float.MaxValue;
            int bestIndex = -1;
            for (int i = 0; i < zones.Count; i++)
            {
                var zone = zones[i];
                if (zone.Kind != ZoneKind.Extraction || now >= zone.ExpiresAt) continue;

                float d = FlatSqrDistance(position, zone.Position);
                if (insideOnly && d > zone.Radius * zone.Radius) continue;

                if (d < best)
                {
                    best = d;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        // ── Salir ─────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Avanza el reloj de salida de un jugador. Salir del circulo o recibir un golpe lo vuelve
        /// a cero. Devuelve true el tick en que se completa.
        /// </summary>
        public static bool AdvanceExtraction(ref float progress, bool inside, bool hurt, float dt, float required)
        {
            if (!inside || hurt)
            {
                progress = 0f;
                return false;
            }

            progress += dt;
            if (progress >= required - k_Epsilon)
            {
                progress = required;
                return true;
            }

            return false;
        }

        /// <summary>El avance como porcentaje 0-100, para mandarlo en un byte.</summary>
        public static byte ProgressPercent(float progress, float required)
        {
            if (required <= 0f) return 0;
            return (byte)Mathf.Clamp(Mathf.RoundToInt(progress / required * 100f), 0, 100);
        }

        // ── Resolver una fila ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Salio por una salida: lo que llevaba pasa al puntaje. Solo vale una vez y solo para
        /// alguien que sigue adentro.
        /// </summary>
        public static void ResolveExtracted(ref ScoreEntry entry)
        {
            if (entry.Status != RaidStatus.InRaid) return;

            entry.Score += entry.Carried;
            entry.Carried = 0;
            entry.ExtractProgress = 0;
            entry.Status = RaidStatus.Extracted;
        }

        /// <summary>
        /// Cayo peleando: suelta todo lo que llevaba y queda afuera. Devuelve cuanto solto, que
        /// es el valor del bolso que queda en el piso.
        /// </summary>
        public static int ResolveDown(ref ScoreEntry entry)
        {
            if (entry.Status != RaidStatus.InRaid) return 0;

            int dropped = entry.Carried;
            entry.Carried = 0;
            entry.ExtractProgress = 0;
            entry.Status = RaidStatus.Down;
            return dropped;
        }

        /// <summary>
        /// Termino el reloj: el que seguia adentro lo agarro la cana y pierde lo que llevaba.
        /// Lo que ya habia sacado nadie se lo toca.
        /// </summary>
        public static ScoreEntry ResolveAtTimeout(ScoreEntry entry)
        {
            if (entry.Status != RaidStatus.InRaid) return entry;

            entry.Carried = 0;
            entry.ExtractProgress = 0;
            entry.Status = RaidStatus.Caught;
            return entry;
        }

        /// <summary>
        /// True si ya no queda ningun humano adentro. Los bots no sostienen una partida: nadie
        /// quiere mirar a los bots pelearse solos. Una fila de deathmatch
        /// (<see cref="RaidStatus.None"/>) no corta nunca.
        /// </summary>
        public static bool ShouldEndRaid(IReadOnlyList<ScoreEntry> entries)
        {
            if (entries == null || entries.Count == 0) return false;

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.Status == RaidStatus.None) return false;
                if (!e.IsBot && e.Status == RaidStatus.InRaid) return false;
            }

            return true;
        }

        // ── Bots ──────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Que hace un bot: junta hasta cubrir su codicia y despues se va, o se va con lo que tenga
        /// cuando cae la cana. Sin salida abierta no hay a donde ir, asi que sigue juntando.
        /// </summary>
        /// <param name="carried">Lo que lleva encima.</param>
        /// <param name="timeRemaining">Segundos que le quedan a la incursion.</param>
        /// <param name="anyExitOpen">Si hay al menos una salida abierta.</param>
        /// <param name="greed">Cuanto quiere juntar antes de irse; cada bot tiene la suya.</param>
        public static BotRaidGoal DecideBotGoal(int carried, float timeRemaining, bool anyExitOpen, int greed)
        {
            if (!anyExitOpen) return BotRaidGoal.Loot;
            if (carried >= greed) return BotRaidGoal.Extract;
            if (carried > 0 && timeRemaining <= ExtractionRules.PoliceThreshold) return BotRaidGoal.Extract;
            return BotRaidGoal.Loot;
        }
    }
}
