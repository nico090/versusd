using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.Messages;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Lo que una muerte le paga a quien la causo. <see cref="Scores"/> en false es "no cobra
    /// nadie", que no es lo mismo que cobrar cero.
    /// </summary>
    public readonly struct KillAward
    {
        /// <summary>Esta muerte no le paga a nadie.</summary>
        public static readonly KillAward Nothing = default;

        /// <summary>False cuando la muerte no se le atribuye a ningun jugador.</summary>
        public readonly bool Scores;

        public readonly int Points;
        public readonly int PlayerKills;
        public readonly int NpcKills;
        public readonly bool KilledBoss;

        /// <summary>Si la muerte merece una linea en el kill feed.</summary>
        public readonly bool ShowsInKillFeed;

        public KillAward(int points, int playerKills, int npcKills, bool killedBoss, bool showsInKillFeed)
        {
            Scores = true;
            Points = points;
            PlayerKills = playerKills;
            NpcKills = npcKills;
            KilledBoss = killedBoss;
            ShowsInKillFeed = showsInKillFeed;
        }
    }

    /// <summary>
    /// Las reglas de puntaje del deathmatch, como funcion pura: entra una muerte y la fase del
    /// match, sale cuanto cobra el que la causo. Vive aparte de <see cref="ServerScoreTracker"/>
    /// —que es un NetworkBehaviour y solo existe con un servidor levantado— para que las reglas se
    /// puedan verificar sin red. Cada una de ellas fue un bug alguna vez.
    /// </summary>
    public static class DeathmatchScoring
    {
        /// <summary>
        /// Puntos que vale matar a un jugador en esta fase: el doble en la final.
        /// </summary>
        public static int PlayerKillValue(MatchPhase phase)
        {
            return phase == MatchPhase.DoubleKills
                ? DeathmatchRules.PointsPerPlayerKill * DeathmatchRules.DoubleKillsMultiplier
                : DeathmatchRules.PointsPerPlayerKill;
        }

        /// <summary>
        /// Resuelve una muerte en un premio. Devuelve <see cref="KillAward.Nothing"/> cuando no
        /// cobra nadie.
        /// </summary>
        public static KillAward Resolve(in LifeStateChangedEventMessage msg, MatchPhase phase)
        {
            if (msg.NewLifeState != LifeState.Dead && msg.NewLifeState != LifeState.Fainted)
            {
                return KillAward.Nothing;
            }

            // Nothing scores during the warm-up. Players can't be hurt then (see
            // ServerCharacter.MatchWarmup), but the imps on the map can be, and a player who
            // spends the tutorial farming them would start the match already ahead.
            if (phase == MatchPhase.Warmup)
            {
                return KillAward.Nothing;
            }

            // Only a player can score. Everything else — killed by the boss, by an imp, by the
            // environment, or by your own AoE — is worth nothing to anybody. That's the design
            // doc's rule: deaths without an attributable player attacker give no points, and a
            // self-kill must never pay out (it was a free-points exploit when it did).
            //
            // "No attacker" is carried by KillerIsNpc, which PublishMessageOnLifeChange forces to
            // true when the lethal inflicter was null. Do NOT test KillerClientId != 0 instead: in
            // a P2P host game the host player legitimately owns connectionId 0.
            if (msg.KillerIsNpc)
            {
                return KillAward.Nothing;
            }

            if (!msg.VictimIsNpc && msg.KillerClientId == msg.VictimClientId)
            {
                return KillAward.Nothing; // suicide
            }

            if (!msg.VictimIsNpc)
            {
                // Player kill — worth double in the final phase.
                return new KillAward(PlayerKillValue(phase), 1, 0, false, true);
            }

            if (msg.CharacterType == CharacterTypeEnum.ImpBoss)
            {
                // Final blow on the boss. Only the player who lands it scores — that's the whole
                // point of the mechanic, so the kill feed has to say so loudly.
                return new KillAward(DeathmatchRules.PointsPerBossKill, 0, 0, true, true);
            }

            // Imp / minor NPC. No kill-feed line — at 1 point each they'd flood it.
            return new KillAward(DeathmatchRules.PointsPerNpcKill, 0, 1, false, false);
        }
    }
}
