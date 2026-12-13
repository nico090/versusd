namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// La voz del juego: como lo relataria una transmision de barrio. Frases del feed, gritos de
    /// gol, avisos de arranque y final, rachas, el zocalo del menu y los nombres de sala.
    /// </summary>
    /// <remarks>
    /// <para>Lo argentino va en como se dice, no en chistes ni en banderas (ver
    /// <c>docs/ARTE.md</c>): voseo, apodos y lunfardo de cancha. Nada de clubes, barras ni
    /// canciones reales.</para>
    ///
    /// <para>Funciones puras y sin estado: quien llama elige la semilla. Asi el mismo evento
    /// dice lo mismo en todos los clientes si la semilla sale de algo de red, y los tests no
    /// dependen del azar.</para>
    /// </remarks>
    public static class Relato
    {
        /// <summary>Feed de bajas. {0} el que bajo, {1} el que cayo.</summary>
        public static readonly string[] Bajas =
        {
            "{0} dejó tirado a {1}",
            "{0} lo durmió a {1}",
            "{0} le bajó la persiana a {1}",
            "{0} lo mandó a la lona a {1}",
            "{0} le dio un baile a {1}",
            "{0} lo mandó a las duchas a {1}",
            "{0} le apagó la luz a {1}",
            "{0} lo sacó de la cancha a {1}",
        };

        /// <summary>El grito de gol, arriba al medio.</summary>
        public static readonly string[] Gritos =
        {
            "¡GOOOOOL!", "¡GOLAZO!", "¡ADENTRO!", "¡LA PUSO EN EL ÁNGULO!", "¡INFLÓ LA RED!", "¡TOMÁ!",
        };

        /// <summary>Arranque de la partida, por modo.</summary>
        public static readonly string[] ArranqueTodosContraTodos =
            { "¡EMPIEZA LA PARTIDA!", "¡SE ARMÓ!", "¡ARRANCA EL BAILE!" };

        public static readonly string[] ArranqueFutbol =
            { "¡RUEDA LA PELOTA!", "¡PITA EL REFERÍ!", "¡ARRANCA EL PICADO!" };

        public static readonly string[] ArranqueExtraccion =
            { "¡A JUNTAR BOTÍN!", "¡ADENTRO DEL PUERTO!", "¡A LA CARGA!" };

        /// <summary>Final de la partida, por modo.</summary>
        public static readonly string[] FinalTodosContraTodos =
            { "¡SE ACABÓ EL TIEMPO!", "¡TERMINÓ EL BAILE!", "¡SE ACABÓ!" };

        public static readonly string[] FinalFutbol =
            { "¡FINAL DEL PARTIDO!", "¡PITAZO FINAL!", "¡NO HAY MÁS!" };

        public static readonly string[] FinalExtraccion =
            { "¡TERMINÓ LA INCURSIÓN!", "¡SE CERRÓ EL PUERTO!" };

        /// <summary>
        /// Titulares del zocalo EN VIVO del menu, ademas de los consejos. Separados con el punto
        /// de oro que ya usa el zocalo.
        /// </summary>
        public static readonly string[] Zocalo =
        {
            "Hoy hay picado en el potrero: el que trae la pelota juega",
            "El que la tira afuera la va a buscar",
            "Pronóstico: noche fresca, ideal para el chori de la previa",
            "Arquero que no ataja, al banco",
            "Se juega con lo que hay: piedras, palos y una molotov",
            "Cayó la cana al puerto: los muchachos salieron por la lancha",
            "Gambeta, caño y a cobrar",
            "En el barrio no se suspende por lluvia",
        };

        /// <summary>Lo que dicen los trapos de la tribuna. Frases de tribuna genericas, de nadie.</summary>
        public static readonly string[] Trapos =
        {
            "AGUANTE", "LA BANDA", "SIEMPRE PRESENTE", "DE LA CUNA AL CAJÓN",
            "NUNCA TE DEJAMOS", "VAMOS", "LOCAL", "PASIÓN",
            "EL BARRIO TE BANCA", "PURO CORAZÓN", "MI VIEJO ME TRAJO", "TE SIGO A TODOS LADOS",
        };

        /// <summary>Formatos para nombrar una sala sin nombre. {0} es el barrio.</summary>
        public static readonly string[] FormatosDeSala =
            { "Picado en {0}", "Potrero de {0}", "La canchita de {0}", "El campito de {0}" };

        /// <summary>Barrios y ciudades para las salas sin nombre. Lugares, no clubes.</summary>
        public static readonly string[] Barrios =
        {
            "Floresta", "Boedo", "Mataderos", "Barracas", "Pompeya", "Villa Crespo", "Chacarita",
            "Saavedra", "Lugano", "Parque Patricios", "Wilde", "Lanús", "Quilmes", "Ciudadela",
            "Caseros", "Haedo", "Berisso", "Rosario", "Alta Córdoba", "Tucumán",
        };

        /// <summary>
        /// Segundos entre dos bajas del mismo jugador para que cuenten como racha.
        /// </summary>
        public const float SegundosDeRacha = 6f;

        /// <summary>Un elemento de la lista elegido por la semilla. Cualquier int sirve.</summary>
        public static string Pick(string[] pool, int seed)
        {
            if (pool == null || pool.Length == 0) return string.Empty;
            return pool[(seed & int.MaxValue) % pool.Length];
        }

        /// <summary>La linea del feed para una baja.</summary>
        public static string Baja(string killer, string victim, int seed) =>
            string.Format(Pick(Bajas, seed), killer, victim);

        /// <summary>El grito de gol.</summary>
        public static string Grito(int seed) => Pick(Gritos, seed);

        /// <summary>
        /// Como sigue la racha de un jugador: si la baja anterior fue hace menos de
        /// <see cref="SegundosDeRacha"/>, suma; si no, arranca de nuevo en 1.
        /// </summary>
        public static int SiguienteRacha(int previous, float lastKillTime, float now)
        {
            if (previous <= 0 || now - lastKillTime > SegundosDeRacha) return 1;
            return previous + 1;
        }

        /// <summary>
        /// El aviso grande de una racha, o null si con esa cantidad no hay nada que gritar.
        /// </summary>
        public static string Racha(string player, int streak)
        {
            if (streak < 2 || string.IsNullOrEmpty(player)) return null;
            string name = player.ToUpperInvariant();
            switch (streak)
            {
                case 2: return $"¡DOBLETE DE {name}!";
                case 3: return $"¡TRIPLETE DE {name}!";
                case 4: return $"¡{name} ESTÁ ENDIABLADO!";
                default: return $"¡QUE ALGUIEN PARE A {name}!";
            }
        }

        /// <summary>
        /// Un nombre de sala para cuando el jugador la deja vacia: "Potrero de Boedo · K7Q2".
        /// El sufijo sigue siendo lo que la hace unica (el master rechaza nombres repetidos).
        /// </summary>
        public static string NombreDeSala(int seedFormato, int seedBarrio, string suffix)
        {
            string place = string.Format(Pick(FormatosDeSala, seedFormato), Pick(Barrios, seedBarrio));
            return string.IsNullOrEmpty(suffix) ? place : $"{place} · {suffix}";
        }

        /// <summary>
        /// Lo que dice la pantalla de carga en vez del nombre interno de la escena ("BossRoom" es
        /// herencia del sample). Una escena que no esta en la lista se muestra como viene.
        /// </summary>
        public static string Escena(string sceneName)
        {
            switch (sceneName)
            {
                case "MainMenu": return "VOLVIENDO AL BARRIO";
                case "CharSelect": return "AL VESTUARIO";
                case "BossRoom": return "SALIENDO A LA CANCHA";
                case "PostGame": return "EL RESUMEN DEL PARTIDO";
                default: return sceneName;
            }
        }

        /// <summary>Todas las frases del zocalo juntas, con el separador dorado.</summary>
        public static string ZocaloCompleto(string separator)
        {
            return string.Join(separator, Zocalo) + separator;
        }
    }
}
