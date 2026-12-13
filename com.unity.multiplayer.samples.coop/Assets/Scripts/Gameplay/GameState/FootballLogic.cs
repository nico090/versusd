using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// La fisica de la pelota y el gol, como funciones puras: sin NavMesh, sin red y sin reloj.
    /// </summary>
    /// <remarks>
    /// Todo en el plano XZ: la pelota rueda, no vuela. La altura la pone quien la dibuja, apoyandola
    /// en el piso. Lo que necesita el mundo (paredes, personajes) esta en
    /// <see cref="ServerFootballDirector"/>; aca queda lo que se puede testear.
    /// </remarks>
    public static class FootballLogic
    {
        /// <summary>Un vector sin su componente vertical.</summary>
        public static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// La velocidad de la pelota despues de que la toca alguien parado en
        /// <paramref name="kickerPosition"/>: sale para el lado contrario a quien la toco, con
        /// algo de lo que ya traia, y nunca pasa el tope.
        /// </summary>
        public static Vector3 Kick(Vector3 ballPosition, Vector3 kickerPosition, Vector3 currentVelocity,
            float speed = FootballRules.KickSpeed)
        {
            var away = Flat(ballPosition - kickerPosition);
            if (away.sqrMagnitude < 1e-6f)
            {
                // Encima de la pelota: sale para donde iba, o para adelante si estaba quieta.
                away = Flat(currentVelocity).sqrMagnitude > 1e-6f ? Flat(currentVelocity) : Vector3.forward;
            }

            var velocity = away.normalized * speed + Flat(currentVelocity) * FootballRules.KickCarry;
            return Vector3.ClampMagnitude(velocity, FootballRules.MaxSpeed);
        }

        /// <summary>Avanza la pelota un paso y la frena por rozamiento.</summary>
        public static void Step(ref Vector3 position, ref Vector3 velocity, float dt,
            float friction = FootballRules.Friction)
        {
            velocity = Flat(velocity);
            position += velocity * dt;
            velocity *= Mathf.Exp(-friction * dt);
            if (velocity.magnitude < FootballRules.StopSpeed)
            {
                velocity = Vector3.zero;
            }
        }

        /// <summary>Rebote contra una pared de normal <paramref name="normal"/>, perdiendo fuerza.</summary>
        public static Vector3 Bounce(Vector3 velocity, Vector3 normal)
        {
            var n = Flat(normal);
            if (n.sqrMagnitude < 1e-6f)
            {
                return -Flat(velocity) * FootballRules.WallRestitution;
            }

            return Vector3.Reflect(Flat(velocity), n.normalized) * FootballRules.WallRestitution;
        }

        /// <summary>
        /// Lo que una explosion en <paramref name="centre"/> le hace a la pelota: la despide hacia
        /// afuera, un poco menos cuanto mas lejos la agarra. Cero si no la alcanza.
        /// </summary>
        public static Vector3 BlastImpulse(Vector3 ball, Vector3 centre, float radius, float speed, Vector3 fallback)
        {
            var away = Flat(ball - centre);
            float reach = radius + FootballRules.BallRadius;
            if (away.sqrMagnitude > reach * reach) return Vector3.zero;

            float distance = away.magnitude;
            if (distance < 1e-3f)
            {
                // Justo encima: sale para donde miraba el que la tiro.
                away = Flat(fallback).sqrMagnitude > 1e-6f ? Flat(fallback) : Vector3.forward;
            }

            return away.normalized * (speed * Mathf.Lerp(1f, 0.6f, distance / reach));
        }

        /// <summary>
        /// Lo que un tiro o un golpe de <paramref name="from"/> a <paramref name="to"/>, de ancho
        /// <paramref name="width"/>, le hace a la pelota: la saca en la direccion del tiro. Cero si
        /// pasa lejos, de costado o por arriba.
        /// </summary>
        public static Vector3 LineImpulse(Vector3 ball, Vector3 from, Vector3 to, float width, float speed)
        {
            var line = to - from;
            var flat = Flat(line);
            if (flat.sqrMagnitude < 1e-6f) return Vector3.zero;

            float t = Mathf.Clamp01(Vector3.Dot(Flat(ball - from), flat) / flat.sqrMagnitude);
            var closest = from + line * t;
            float reach = width + FootballRules.BallRadius;
            if (Flat(ball - closest).sqrMagnitude > reach * reach) return Vector3.zero;

            // Un tiro que pasa por arriba de la cabeza no la toca.
            if (Mathf.Abs(closest.y - ball.y) > 1.6f) return Vector3.zero;

            return flat.normalized * speed;
        }

        /// <summary>Hacia donde mira la boca de un arco: hacia el medio de la cancha.</summary>
        public static Vector3 GoalInward(Vector3 goal, Vector3 centre)
        {
            var inward = Flat(centre - goal);
            return inward.sqrMagnitude < 1e-4f ? Vector3.forward : inward.normalized;
        }

        /// <summary>
        /// Una posicion vista desde un arco: <c>x</c> es cuanto se corre al costado del medio de la
        /// boca, <c>y</c> cuanto paso la linea de gol hacia la red (negativo: todavia en la cancha).
        /// </summary>
        public static Vector2 GoalLocal(Vector3 position, Vector3 goal, Vector3 inward)
        {
            var d = Flat(position - goal);
            var across = Vector3.Cross(Vector3.up, inward);
            return new Vector2(Vector3.Dot(d, across), -Vector3.Dot(d, inward));
        }

        /// <summary>
        /// True si la pelota, yendo de <paramref name="from"/> a <paramref name="to"/>, cruza la
        /// linea de gol de frente y entre los palos, con lugar para pasar entera.
        /// </summary>
        public static bool CrossesMouth(Vector3 from, Vector3 to, Vector3 goal, Vector3 inward)
        {
            var a = GoalLocal(from, goal, inward);
            var b = GoalLocal(to, goal, inward);
            if (a.y > 0f || b.y <= 0f) return false;
            float t = a.y / (a.y - b.y);
            float lateral = Mathf.Lerp(a.x, b.x, t);
            return Mathf.Abs(lateral) <= FootballRules.GoalWidth * 0.5f - FootballRules.BallRadius;
        }

        /// <summary>
        /// True si la pelota paso entera la linea de gol y esta adentro del arco. Solo es gol si
        /// ademas entro de frente (<see cref="CrossesMouth"/>): por atras o por el costado la red
        /// no la deja pasar.
        /// </summary>
        public static bool FullyIn(Vector3 ball, Vector3 goal, Vector3 inward)
        {
            var p = GoalLocal(ball, goal, inward);
            float r = FootballRules.BallRadius;
            return p.y >= r && p.y <= FootballRules.GoalDepth
                && Mathf.Abs(p.x) <= FootballRules.GoalWidth * 0.5f - r;
        }

        /// <summary>
        /// El arco como cosa solida: los palos, los costados y el fondo de la red. Devuelve true si
        /// la pelota, yendo de <paramref name="from"/> a <paramref name="to"/>, choca, y en
        /// <paramref name="normal"/> contra que superficie, para hacerla rebotar con
        /// <see cref="Bounce"/>. La boca, entre los palos, queda abierta.
        /// </summary>
        public static bool HitsGoalFrame(Vector3 from, Vector3 to, Vector3 goal, Vector3 inward, out Vector3 normal)
        {
            normal = Vector3.zero;
            var across = Vector3.Cross(Vector3.up, inward);
            var a = GoalLocal(from, goal, inward);
            var b = GoalLocal(to, goal, inward);
            float half = FootballRules.GoalWidth * 0.5f;
            float depth = FootballRules.GoalDepth;
            float r = FootballRules.BallRadius;

            // Ya adentro de la red: no se sale por los costados ni por el fondo. Solo frena lo que
            // va para afuera: lo que vuelve hacia el medio de la red pasa siempre, si no la pelota
            // apoyada contra la red quedaba trabada.
            if (a.y > 0f && a.y < depth && Mathf.Abs(a.x) < half)
            {
                if (Mathf.Abs(b.x) > half - r && Mathf.Abs(b.x) > Mathf.Abs(a.x)) { normal = across; return true; }
                if (b.y > depth - r && b.y > a.y) { normal = inward; return true; }
                return false;
            }

            // Afuera: choca contra la caja del arco, agrandada en el radio de la pelota. Solo al
            // entrar a la caja; si ya estaba en el borde (detras de la red, pegada), se deja que
            // se vaya: frenarla ahi la dejaba trabada detras del arco.
            if (InFrameBox(a, half, depth, r)) return false;
            if (!InFrameBox(b, half, depth, r)) return false;

            if (a.y <= 0f)
            {
                // De frente: por la boca entra; contra un palo, rebota para la cancha.
                if (CrossesMouth(from, to, goal, inward)) return false;
                normal = inward;
                return true;
            }

            // De costado o de atras: la red.
            normal = Mathf.Abs(a.x) >= half ? across : inward;
            return true;
        }

        static bool InFrameBox(Vector2 p, float half, float depth, float r) =>
            p.y > 0f && p.y < depth + r && Mathf.Abs(p.x) < half + r;

        /// <summary>
        /// A donde tiene que empujar la pelota un bot para meterla en <paramref name="goal"/>. Si la
        /// pelota quedo al lado o detras del arco, primero la saca para el frente: empujarla
        /// derecho al arco la estrella contra la red.
        /// </summary>
        public static Vector3 ShotTarget(Vector3 ball, Vector3 goal, Vector3 inward)
        {
            var p = GoalLocal(ball, goal, inward);
            float half = FootballRules.GoalWidth * 0.5f;

            // En la cancha, de frente: al fondo de la red, por el medio.
            if (p.y < -1f && Mathf.Abs(p.x) < half + Mathf.Abs(p.y)) return goal - inward * 0.6f;

            // Detras o al lado: por afuera del palo hacia el frente.
            var across = Vector3.Cross(Vector3.up, inward);
            float side = p.x >= 0f ? 1f : -1f;
            if (p.y > -1f && Mathf.Abs(p.x) < half + 1.5f)
            {
                return goal + across * side * (half + 2.5f) + inward * 0.5f;
            }

            return goal + inward * 3f;
        }

        /// <summary>True si <paramref name="kicker"/> alcanza a tocar la pelota.</summary>
        public static bool InReach(Vector3 ballPosition, Vector3 kicker, float reach = FootballRules.KickReach)
        {
            return Flat(ballPosition - kicker).sqrMagnitude <= reach * reach;
        }

        /// <summary>
        /// Donde van los dos arcos: en las puntas del lado largo de la cancha, un poco adentro del
        /// borde. <paramref name="min"/> y <paramref name="max"/> son las esquinas de la zona
        /// caminable.
        /// </summary>
        public static void PlaceGoals(Vector3 min, Vector3 max, out Vector3 goalA, out Vector3 goalB,
            float pullIn = FootballRules.GoalPullIn)
        {
            var centre = (min + max) * 0.5f;
            var size = max - min;

            if (size.x >= size.z)
            {
                float half = Mathf.Max(0f, size.x * 0.5f - pullIn);
                goalA = new Vector3(centre.x - half, centre.y, centre.z);
                goalB = new Vector3(centre.x + half, centre.y, centre.z);
            }
            else
            {
                float half = Mathf.Max(0f, size.z * 0.5f - pullIn);
                goalA = new Vector3(centre.x, centre.y, centre.z - half);
                goalB = new Vector3(centre.x, centre.y, centre.z + half);
            }
        }

        /// <summary>El arco mas cercano a la pelota: al que un bot la va a empujar.</summary>
        public static Vector3 NearestGoal(Vector3 ball, Vector3 goalA, Vector3 goalB) =>
            Flat(ball - goalA).sqrMagnitude <= Flat(ball - goalB).sqrMagnitude ? goalA : goalB;

        /// <summary>
        /// A donde camina un bot que quiere meter la pelota en <paramref name="goal"/>. Como se
        /// patea caminando contra ella y sale para el lado contrario, primero se pone detras
        /// (del lado opuesto al arco) y recien alineado camina a traves de la pelota.
        /// </summary>
        public static Vector3 BotApproachPoint(Vector3 bot, Vector3 ball, Vector3 goal,
            float behind = 1.1f, float lane = 0.7f)
        {
            var toGoal = Flat(goal - ball);
            if (toGoal.sqrMagnitude < 1e-4f)
            {
                return ball;
            }

            toGoal.Normalize();
            var fromBall = Flat(bot - ball);
            float along = Vector3.Dot(fromBall, toGoal);
            float sideways = (fromBall - toGoal * along).magnitude;

            // Detras de la pelota y en el carril: a empujarla, pasandola de largo hacia el arco.
            if (along < 0f && sideways <= lane)
            {
                return ball + toGoal * 1.5f;
            }

            return ball - toGoal * behind;
        }

        /// <summary>
        /// Lo que vale un gol segun el modo: puntos o plata encima. En el modo futbol, el tramo
        /// final (<paramref name="finalStretch"/>) lo duplica.
        /// </summary>
        public static int GoalReward(GameMode mode, bool finalStretch = false)
        {
            switch (mode)
            {
                case GameMode.Extraction: return FootballRules.ExtractionGoalCash;
                case GameMode.Football: return FootballRules.FootballGoalPoints * (finalStretch ? 2 : 1);
                default: return FootballRules.DeathmatchGoalPoints;
            }
        }
    }
}
