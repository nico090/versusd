using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;
using Kind = VersusD.Gameplay.GameState.ArenaLayout.Kind;
using Piece = VersusD.Gameplay.GameState.ArenaLayout.Piece;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// La cara de cada pieza del mapa (<see cref="ArenaLayout"/>): texturas armadas en codigo
    /// (cesped con franjas, tierra, adoquines, ladrillo, chapa acanalada) y modelos de
    /// primitivas (autos, kiosco, contenedores, gruas, tribunas, vallas con publicidad).
    /// </summary>
    /// <remarks>
    /// <para>Solo cliente. Las colisiones y la navegacion las arma <see cref="ArenaBuilder"/> en
    /// los dos lados; esto cuelga los graficos de la misma raiz y no agrega un solo collider.</para>
    ///
    /// <para>Los materiales parten de un material URP/Lit que ya usa el proyecto (el de las rocas
    /// de la arena original), copiado: asi el shader seguro esta en el build, cosa que un
    /// <c>Shader.Find</c> no garantiza.</para>
    /// </remarks>
    public static partial class ClientArenaVisuals
    {
        static Material s_Template;
        static readonly Dictionary<string, Material> s_Materials = new Dictionary<string, Material>();

        // Publicidades inventadas: ninguna marca real.
        static readonly string[] k_Sponsors =
        {
            "YERBA LA TRANQUERA", "ALFAJORES DOÑA ROSA", "CHORI EL TANO", "PARRILLA EL FOGÓN",
            "FIAMBRERÍA LA ESQUINA", "SODA EL SIFÓN", "PIZZERÍA LA CANCHITA", "COLECTIVOS LÍNEA 64",
        };

        static readonly Color[] k_CarColors =
        {
            new Color(0.45f, 0.68f, 0.85f), new Color(0.48f, 0.10f, 0.12f), new Color(0.20f, 0.36f, 0.22f),
            new Color(0.90f, 0.88f, 0.80f), new Color(0.85f, 0.62f, 0.18f), new Color(0.30f, 0.30f, 0.34f),
        };

        static readonly Color[] k_ContainerColors =
        {
            new Color(0.62f, 0.22f, 0.12f), new Color(0.12f, 0.32f, 0.62f), new Color(0.16f, 0.45f, 0.30f),
            new Color(0.88f, 0.45f, 0.12f), new Color(0.55f, 0.57f, 0.60f), new Color(0.78f, 0.70f, 0.20f),
        };

        public static void Install()
        {
            if (Application.isBatchMode) return;
            ArenaBuilder.DressPieces = Dress;
        }

        static void Dress(Transform root, GameMode mode, List<Piece> pieces)
        {
            var visuals = new GameObject("Graficos").transform;
            visuals.SetParent(root, false);

            foreach (var piece in pieces)
            {
                var holder = new GameObject(piece.Kind.ToString()).transform;
                holder.SetParent(visuals, false);
                holder.position = piece.Position;
                holder.rotation = Quaternion.Euler(0f, piece.Yaw, 0f);

                switch (piece.Kind)
                {
                    case Kind.Floor: Floor(holder, piece, mode); break;
                    case Kind.Wall: Wall(holder, piece, mode); break;
                    case Kind.AdBoard: AdBoard(holder, piece); break;
                    case Kind.Stand: Stand(holder, piece); break;
                    case Kind.Bench: Bench(holder, piece); break;
                    case Kind.CornerFlag: CornerFlag(holder); break;
                    case Kind.Car: Car(holder, piece); break;
                    case Kind.LowWall: Box(holder, piece.Size, Brick(piece.Size.x, piece.Size.y), 0f); break;
                    case Kind.Barrel: Barrel(holder, piece); break;
                    case Kind.Tree: Tree(holder, piece); break;
                    case Kind.Kiosk: Kiosk(holder, piece); break;
                    case Kind.Container: Container(holder, piece); break;
                    case Kind.Crane: Crane(holder, piece); break;
                    case Kind.Pallet: Pallet(holder, piece); break;
                    case Kind.Lamp: Lamp(holder, piece); break;
                    case Kind.Shed: Shed(holder, piece); break;
                    case Kind.Sign: CapoSign(holder, piece); break;
                    case Kind.Bollard: Bollard(holder, piece); break;
                    case Kind.Ship: Ship(holder, piece); break;
                    case Kind.Gangway: Gangway(holder, piece); break;
                    case Kind.Truck: Truck(holder, piece); break;
                    case Kind.Gate: Gate(holder, piece); break;
                    case Kind.Wagon: Wagon(holder, piece); break;
                    case Kind.Rails: Rails(holder, piece); break;
                    case Kind.FloorPatch: FloorPatch(holder, piece); break;
                    case Kind.Crate: Crate(holder, piece); break;
                }
            }
        }

        // ── Piezas ────────────────────────────────────────────────────────────────────────────

        static void Floor(Transform at, Piece piece, GameMode mode)
        {
            Texture2D texture;
            Vector2 tiling;
            switch (mode)
            {
                case GameMode.Football:
                    texture = Tex("cesped", GrassStripes);
                    // Una franja clara y una oscura cada 8 m, a lo largo del lado largo.
                    tiling = piece.Size.x >= piece.Size.z
                        ? new Vector2(piece.Size.x / 8f, 1f)
                        : new Vector2(1f, piece.Size.z / 8f);
                    if (piece.Size.x < piece.Size.z) texture = Tex("cesped_z", GrassStripesZ);
                    break;
                case GameMode.Extraction:
                    texture = Tex("adoquin", Cobbles);
                    tiling = new Vector2(piece.Size.x / 2.5f, piece.Size.z / 2.5f);
                    break;
                default:
                    texture = Tex("tierra", Dirt);
                    tiling = new Vector2(piece.Size.x / 6f, piece.Size.z / 6f);
                    break;
            }

            // Un plano arriba de la losa: el cubo estiraria la textura de los costados.
            var top = Piece(PrimitiveType.Quad, at, Lit("piso_" + mode, Color.white, texture, tiling));
            top.localPosition = new Vector3(0f, piece.Size.y + 0.01f, 0f);
            top.localRotation = Quaternion.Euler(90f, 0f, 0f);
            top.localScale = new Vector3(piece.Size.x, piece.Size.z, 1f);
        }

        static void Wall(Transform at, Piece piece, GameMode mode)
        {
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            if (mode == GameMode.Extraction)
            {
                // Galpones de chapa acanalada, de un color por tramo.
                var colour = k_ContainerColors[piece.Variant % k_ContainerColors.Length] * 0.85f;
                Box(at, piece.Size, Lit("galpon" + piece.Variant % k_ContainerColors.Length, colour,
                    Tex("chapa", Corrugated), new Vector2(length / 1.2f, 1f)), 0f);
                return;
            }

            Box(at, piece.Size, Brick(length, piece.Size.y), 0f);

            // Grafitis: un tramo de cada tres lleva una mancha de color con una palabra.
            if (piece.Variant % 3 == 0)
            {
                string[] words = { "AGUANTE", "VAMOS", "LA BANDA", "PIBES", "BARRIO" };
                var graffiti = Text(at, words[piece.Variant / 3 % words.Length], 2.2f,
                    ClubColors.At(piece.Variant).Primary, piece.Size);
                graffiti.fontStyle = FontStyles.Bold | FontStyles.Italic;
            }
        }

        static void AdBoard(Transform at, Piece piece)
        {
            var colour = ClubColors.At(piece.Variant).Primary;
            Box(at, piece.Size, Lit("valla" + piece.Variant % ClubColors.All.Length, colour), 0f);
            var sponsor = k_Sponsors[(piece.Variant + Mathf.RoundToInt(piece.Position.x + piece.Position.z)) & 7];
            var text = Text(at, sponsor, 1.6f, ClubColors.Luma(colour) > 0.5f ? new Color(0.06f, 0.06f, 0.1f) : Color.white,
                piece.Size);
            text.fontStyle = FontStyles.Bold;
        }

        static void Stand(Transform at, Piece piece)
        {
            // Hormigon gris con una fila de butacas de color arriba de cada escalon.
            Box(at, piece.Size, Lit("hormigon", new Color(0.66f, 0.66f, 0.68f), Tex("hormigon_tex", Concrete),
                new Vector2(Mathf.Max(1f, Mathf.Round(Mathf.Max(piece.Size.x, piece.Size.z) / 4f)), 1f)), 0f);
            var seats = Piece(PrimitiveType.Cube, at, Lit("butaca" + piece.Variant, ClubColors.At(piece.Variant * 2 + 1).Primary));
            seats.localPosition = new Vector3(0f, piece.Size.y + 0.15f, 0f);
            seats.localScale = new Vector3(piece.Size.x * 0.98f, 0.3f, piece.Size.z * 0.6f);
        }

        static void Bench(Transform at, Piece piece)
        {
            Box(at, new Vector3(piece.Size.x, 0.5f, piece.Size.z), Lit("banco", new Color(0.15f, 0.35f, 0.75f)), 0f);
            var roof = Piece(PrimitiveType.Cube, at, Lit("techo_banco", new Color(0.8f, 0.9f, 1f, 1f)));
            roof.localPosition = new Vector3(0f, piece.Size.y, 0f);
            roof.localScale = new Vector3(piece.Size.x * 1.05f, 0.08f, piece.Size.z * 1.2f);
        }

        static void CornerFlag(Transform at)
        {
            var pole = Piece(PrimitiveType.Cylinder, at, Lit("palo_blanco", Color.white));
            pole.localPosition = new Vector3(0f, 0.8f, 0f);
            pole.localScale = new Vector3(0.05f, 0.8f, 0.05f);
            var flag = Piece(PrimitiveType.Cube, at, Lit("banderin_rojo", new Color(0.9f, 0.15f, 0.12f)));
            flag.localPosition = new Vector3(0.18f, 1.45f, 0f);
            flag.localScale = new Vector3(0.32f, 0.22f, 0.02f);
        }

        static void Car(Transform at, Piece piece)
        {
            // Un auto de barrio: carroceria baja y redondeada, cabina con parabrisas inclinado,
            // paragolpes, faros y ruedas con llanta. Mira a lo largo de Z.
            var colour = k_CarColors[piece.Variant % k_CarColors.Length];
            var paint = Lit("auto" + piece.Variant % k_CarColors.Length, colour);
            float w = piece.Size.x, l = piece.Size.z;
            Rounded(at, paint, new Vector3(0f, 0.62f, 0f), new Vector3(w, 0.62f, l), 0.2f);
            Rounded(at, paint, new Vector3(0f, 1.12f, -l * 0.06f), new Vector3(w * 0.86f, 0.5f, l * 0.52f), 0.16f, 0.72f);
            // Los vidrios: la misma cabina, un poco mas chica de alto y apenas mas ancha.
            Rounded(at, Lit("vidrio", new Color(0.16f, 0.24f, 0.32f)), new Vector3(0f, 1.15f, -l * 0.06f),
                new Vector3(w * 0.88f, 0.34f, l * 0.5f), 0.1f, 0.7f);
            var bumper = Lit("paragolpes", new Color(0.14f, 0.14f, 0.16f));
            foreach (float end in new[] { -1f, 1f })
            {
                Rounded(at, bumper, new Vector3(0f, 0.42f, end * l * 0.5f), new Vector3(w * 0.96f, 0.16f, 0.14f), 0.06f);
                var facing = Quaternion.Euler(0f, end > 0f ? 0f : 180f, 0f);
                foreach (float side in new[] { -1f, 1f })
                {
                    Lamp(at, new Vector3(side * w * 0.34f, 0.7f, end * (l * 0.5f + 0.01f)), facing, 0.2f,
                        end > 0f ? new Color(1f, 0.96f, 0.8f) : new Color(0.85f, 0.12f, 0.1f), end > 0f ? "faro" : "faro_trasero");
                }
            }

            var sideways = Quaternion.Euler(0f, 0f, 90f);
            foreach (var side in new[] { -1f, 1f })
            foreach (var end in new[] { -1f, 1f })
            {
                Wheel(at, new Vector3(side * w * 0.47f, 0.32f, end * l * 0.31f), 0.62f, 0.24f, sideways,
                    new Color(0.55f, 0.56f, 0.6f));
            }
        }

        static void Barrel(Transform at, Piece piece)
        {
            // Tacho con fogon: el de la esquina del potrero.
            var drum = Piece(PrimitiveType.Cylinder, at, Lit("tacho", new Color(0.25f, 0.32f, 0.45f)));
            drum.localPosition = new Vector3(0f, piece.Size.y * 0.5f, 0f);
            drum.localScale = new Vector3(piece.Size.x, piece.Size.y * 0.5f, piece.Size.z);
            if (piece.Variant % 2 == 0)
            {
                var fire = Piece(PrimitiveType.Sphere, at, Unlit("fuego", new Color(1f, 0.55f, 0.15f)));
                fire.localPosition = new Vector3(0f, piece.Size.y + 0.1f, 0f);
                fire.localScale = new Vector3(0.6f, 0.4f, 0.6f);
                var light = new GameObject("Fogon").AddComponent<Light>();
                light.transform.SetParent(at, false);
                light.transform.localPosition = new Vector3(0f, piece.Size.y + 0.6f, 0f);
                light.type = LightType.Point;
                light.color = new Color(1f, 0.6f, 0.25f);
                light.range = 6f;
                light.intensity = 1.6f;
                light.shadows = LightShadows.None;
            }
        }

        static void Tree(Transform at, Piece piece)
        {
            var trunk = Piece(PrimitiveType.Cylinder, at, Lit("tronco", new Color(0.36f, 0.24f, 0.15f)));
            trunk.localPosition = new Vector3(0f, 1.3f, 0f);
            trunk.localScale = new Vector3(0.45f, 1.3f, 0.45f);
            var leaves = Lit("copa", new Color(0.20f, 0.48f, 0.18f));
            for (int i = 0; i < 3; i++)
            {
                var crown = Piece(PrimitiveType.Sphere, at, leaves);
                crown.localPosition = new Vector3((i - 1) * 0.7f, 3.3f + (i % 2) * 0.5f, (i % 2) * 0.5f);
                crown.localScale = Vector3.one * (2.2f - (i % 2) * 0.4f);
            }
        }

        static void Kiosk(Transform at, Piece piece)
        {
            Box(at, piece.Size, Lit("kiosco", new Color(0.96f, 0.84f, 0.30f)), 0f);
            var awning = Piece(PrimitiveType.Cube, at, Lit("toldo", new Color(0.85f, 0.15f, 0.15f)));
            awning.localPosition = new Vector3(0f, piece.Size.y + 0.1f, piece.Size.z * 0.55f);
            awning.localRotation = Quaternion.Euler(-15f, 0f, 0f);
            awning.localScale = new Vector3(piece.Size.x * 1.15f, 0.08f, 1.4f);
            var sign = Text(at, "KIOSCO", 1.4f, new Color(0.85f, 0.15f, 0.15f), piece.Size);
            sign.transform.localPosition += Vector3.up * piece.Size.y * 0.25f;
        }

        static void Container(Transform at, Piece piece)
        {
            var colour = k_ContainerColors[piece.Variant % k_ContainerColors.Length];
            bool stacked = piece.Size.y > 3f;
            float level = stacked ? piece.Size.y * 0.5f : piece.Size.y;
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            var bottom = new Vector3(piece.Size.x, level, piece.Size.z);
            Box(at, bottom, Lit("cont" + piece.Variant % k_ContainerColors.Length, colour, Tex("chapa", Corrugated),
                new Vector2(length / 0.6f, 1f)), 0f);
            if (stacked)
            {
                var top = k_ContainerColors[(piece.Variant / 7 + 2) % k_ContainerColors.Length];
                Box(at, bottom, Lit("cont" + (piece.Variant / 7 + 2) % k_ContainerColors.Length, top,
                    Tex("chapa", Corrugated), new Vector2(length / 0.6f, 1f)), level);
            }
        }

        static void Crane(Transform at, Piece piece)
        {
            var yellow = Lit("grua", new Color(0.95f, 0.72f, 0.10f));
            foreach (var x in new[] { -1f, 1f })
            foreach (var z in new[] { -1f, 1f })
            {
                var leg = Piece(PrimitiveType.Cube, at, yellow);
                leg.localPosition = new Vector3(x * 1.6f, piece.Size.y * 0.35f, z * 1.6f);
                leg.localScale = new Vector3(0.4f, piece.Size.y * 0.7f, 0.4f);
            }

            var beam = Piece(PrimitiveType.Cube, at, yellow);
            beam.localPosition = new Vector3(0f, piece.Size.y * 0.72f, 3f);
            beam.localScale = new Vector3(1f, 1f, 16f);
            var cab = Piece(PrimitiveType.Cube, at, Lit("cabina", new Color(0.85f, 0.2f, 0.15f)));
            cab.localPosition = new Vector3(0f, piece.Size.y * 0.72f - 1.2f, 0f);
            cab.localScale = new Vector3(2f, 1.6f, 2f);
        }

        static void Pallet(Transform at, Piece piece)
        {
            var wood = Lit("madera", new Color(0.66f, 0.50f, 0.32f));
            for (int i = 0; i < 3; i++)
            {
                var board = Piece(PrimitiveType.Cube, at, wood);
                board.localPosition = new Vector3(0f, 0.18f + i * 0.36f, 0f);
                board.localScale = new Vector3(piece.Size.x, 0.3f, piece.Size.z);
            }
        }

        static void Lamp(Transform at, Piece piece)
        {
            var pole = Piece(PrimitiveType.Cylinder, at, Lit("farol", new Color(0.12f, 0.12f, 0.14f)));
            pole.localPosition = new Vector3(0f, piece.Size.y * 0.5f, 0f);
            pole.localScale = new Vector3(0.15f, piece.Size.y * 0.5f, 0.15f);
            var bulb = Piece(PrimitiveType.Sphere, at, Unlit("bombita", new Color(1f, 0.86f, 0.55f)));
            bulb.localPosition = new Vector3(0f, piece.Size.y, 0f);
            bulb.localScale = Vector3.one * 0.45f;
            var light = new GameObject("Luz").AddComponent<Light>();
            light.transform.SetParent(at, false);
            light.transform.localPosition = new Vector3(0f, piece.Size.y - 0.3f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.82f, 0.55f);
            light.range = 12f;
            light.intensity = 2f;
            light.shadows = LightShadows.None;
        }

        // ── El puerto por sectores ────────────────────────────────────────────────────────────

        /// <summary>Pared de galpon. Variant 0 es el del Capo: ladrillo; los otros, chapa de color.</summary>
        static void Shed(Transform at, Piece piece)
        {
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            var material = piece.Variant == 0
                ? Brick(length, piece.Size.y)
                : Lit("galpon_s" + piece.Variant, piece.Variant == 1 ? new Color(0.36f, 0.48f, 0.40f) : new Color(0.52f, 0.54f, 0.58f),
                    Tex("chapa", Corrugated), new Vector2(length / 1.2f, 1f));
            Box(at, piece.Size, material, 0f);
            // Un borde oscuro arriba: la pared se lee como pared desde la camara alta.
            var trim = new Vector3(piece.Size.x + 0.1f, 0.25f, piece.Size.z + 0.1f);
            Box(at, trim, Lit("galpon_borde", new Color(0.12f, 0.12f, 0.14f)), piece.Size.y);
        }

        static void CapoSign(Transform at, Piece piece)
        {
            bool alongX = piece.Size.x >= piece.Size.z;
            var board = new Vector3(alongX ? piece.Size.x : 0.2f, 1.1f, alongX ? 0.2f : piece.Size.x);
            Box(at, board, Lit("cartel_capo", new Color(0.06f, 0.07f, 0.10f)), piece.Size.y - 1.1f);
            var text = Text(at, "EL CAPO", 5f, new Color(0.95f, 0.72f, 0.02f), board);
            text.transform.localPosition += Vector3.up * (piece.Size.y - 1.1f);
            var light = new GameObject("Neon").AddComponent<Light>();
            light.transform.SetParent(at, false);
            light.transform.localPosition = new Vector3(0f, piece.Size.y - 2f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.2f);
            light.range = 10f;
            light.intensity = 2.4f;
            light.shadows = LightShadows.None;
        }

        static void Bollard(Transform at, Piece piece)
        {
            var iron = Lit("bita", new Color(0.10f, 0.11f, 0.13f));
            var post = Piece(PrimitiveType.Cylinder, at, iron);
            post.localPosition = new Vector3(0f, piece.Size.y * 0.5f, 0f);
            post.localScale = new Vector3(piece.Size.x * 0.7f, piece.Size.y * 0.5f, piece.Size.z * 0.7f);
            var cap = Piece(PrimitiveType.Cylinder, at, iron);
            cap.localPosition = new Vector3(0f, piece.Size.y, 0f);
            cap.localScale = new Vector3(piece.Size.x, 0.08f, piece.Size.z);
        }

        static void Ship(Transform at, Piece piece)
        {
            bool alongX = piece.Size.x >= piece.Size.z;
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            float beam = Mathf.Min(piece.Size.x, piece.Size.z);
            Vector3 Along(float l, float h, float w) => alongX ? new Vector3(l, h, w) : new Vector3(w, h, l);
            Vector3 Off(float l, float y) => alongX ? new Vector3(l, y, 0f) : new Vector3(0f, y, l);

            // El agua: lo que hay afuera del muelle. Sin esto el barco flota en el vacio.
            var water = Piece(PrimitiveType.Quad, at, Unlit("agua", new Color(0.05f, 0.10f, 0.20f)));
            water.localPosition = new Vector3(0f, -0.7f, 0f);
            water.localRotation = Quaternion.Euler(90f, 0f, 0f);
            water.localScale = new Vector3(alongX ? length * 3f : beam * 4f, alongX ? beam * 4f : length * 3f, 1f);

            var hull = Piece(PrimitiveType.Cube, at, Lit("casco", new Color(0.55f, 0.12f, 0.10f)));
            hull.localPosition = Off(0f, 0.6f);
            hull.localScale = Along(length, 2.6f, beam);
            var top = Piece(PrimitiveType.Cube, at, Lit("casco_alto", new Color(0.10f, 0.14f, 0.24f)));
            top.localPosition = Off(0f, 2.4f);
            top.localScale = Along(length, 1.2f, beam);
            var cabin = Piece(PrimitiveType.Cube, at, Lit("cabina_barco", new Color(0.92f, 0.90f, 0.84f)));
            cabin.localPosition = Off(-length * 0.32f, 4.2f);
            cabin.localScale = Along(length * 0.2f, 2.6f, beam * 0.8f);
            var funnel = Piece(PrimitiveType.Cylinder, at, Lit("chimenea", new Color(0.95f, 0.72f, 0.02f)));
            funnel.localPosition = Off(-length * 0.32f, 6.6f);
            funnel.localScale = new Vector3(1.1f, 1.2f, 1.1f);
            // Contenedores en cubierta.
            for (int i = 0; i < 4; i++)
            {
                var box = Piece(PrimitiveType.Cube, at,
                    Lit("cont" + (i * 2 + 1) % k_ContainerColors.Length, k_ContainerColors[(i * 2 + 1) % k_ContainerColors.Length],
                        Tex("chapa", Corrugated), new Vector2(10f, 1f)));
                box.localPosition = Off(-length * 0.08f + i * length * 0.13f, 4.1f);
                box.localScale = Along(length * 0.11f, 2.2f, beam * 0.8f);
            }
        }

        static void Gangway(Transform at, Piece piece)
        {
            bool alongX = piece.Size.x >= piece.Size.z;
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            var plank = Piece(PrimitiveType.Cube, at, Lit("madera", new Color(0.66f, 0.50f, 0.32f)));
            plank.localPosition = new Vector3(0f, piece.Size.y, 0f);
            plank.localRotation = alongX ? Quaternion.Euler(0f, 0f, 12f) : Quaternion.Euler(-12f, 0f, 0f);
            plank.localScale = alongX ? new Vector3(length, 0.12f, piece.Size.z) : new Vector3(piece.Size.x, 0.12f, length);
        }

        static void Truck(Transform at, Piece piece)
        {
            bool alongX = piece.Size.x >= piece.Size.z;
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            float width = Mathf.Min(piece.Size.x, piece.Size.z);
            Vector3 Along(float l, float h, float w) => alongX ? new Vector3(l, h, w) : new Vector3(w, h, l);
            Vector3 Off(float l, float y, float w = 0f) => alongX ? new Vector3(l, y, w) : new Vector3(w, y, l);
            int end = piece.Variant % 2 == 0 ? 1 : -1;
            var facing = alongX ? Quaternion.Euler(0f, end > 0 ? 90f : -90f, 0f) : Quaternion.Euler(0f, end > 0 ? 0f : 180f, 0f);

            // El acoplado: chapa acanalada, con los cantos redondeados.
            var trailer = Rounded(at,
                Lit("acoplado" + piece.Variant % k_ContainerColors.Length, k_ContainerColors[piece.Variant % k_ContainerColors.Length],
                    Tex("chapa", Corrugated), new Vector2(length / 0.8f, 1f)),
                Off(-end * length * 0.12f, piece.Size.y * 0.57f), Along(length * 0.72f, piece.Size.y * 0.78f, width), 0.12f);
            trailer.name = "Acoplado";

            // La cabina: redondeada, con el techo un poco angostado y el parabrisas inclinado.
            var cabPaint = Lit("cabina_camion", new Color(0.88f, 0.86f, 0.80f));
            var cab = Rounded(at, cabPaint, Off(end * length * 0.38f, piece.Size.y * 0.44f),
                new Vector3(width * 0.95f, piece.Size.y * 0.74f, length * 0.22f), 0.22f, 0.82f);
            cab.localRotation = facing;
            var glass = Rounded(at, Lit("parabrisas", new Color(0.22f, 0.36f, 0.48f)),
                Off(end * length * 0.4f, piece.Size.y * 0.6f), new Vector3(width * 0.86f, piece.Size.y * 0.24f, length * 0.2f), 0.1f, 0.8f);
            glass.localRotation = facing;

            // Paragolpes, parrilla y faros adelante.
            var dark = Lit("paragolpes", new Color(0.14f, 0.14f, 0.16f));
            var bumper = Rounded(at, dark, Off(end * length * 0.495f, 0.55f), new Vector3(width, 0.24f, 0.18f), 0.07f);
            bumper.localRotation = facing;
            var grille = Rounded(at, dark, Off(end * length * 0.493f, piece.Size.y * 0.3f), new Vector3(width * 0.5f, piece.Size.y * 0.2f, 0.06f), 0.03f);
            grille.localRotation = facing;
            foreach (float side in new[] { -1f, 1f })
            {
                Lamp(at, Off(end * (length * 0.5f + 0.01f), piece.Size.y * 0.3f, side * width * 0.36f), facing, 0.26f,
                    new Color(1f, 0.96f, 0.8f), "faro");
            }

            var sideways = alongX ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.Euler(0f, 0f, 90f);
            foreach (float l in new[] { -0.35f, -0.15f, 0.38f })
            foreach (float side in new[] { -1f, 1f })
            {
                Wheel(at, Off(l * length * end, 0.45f, side * width * 0.48f), 0.9f, 0.3f, sideways, new Color(0.62f, 0.63f, 0.66f));
            }
        }

        static void Gate(Transform at, Piece piece)
        {
            bool alongX = piece.Size.x >= piece.Size.z;
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            var post = Lit("porton_poste", new Color(0.12f, 0.12f, 0.14f));
            foreach (float side in new[] { -0.5f, 0.5f })
            {
                var p = Piece(PrimitiveType.Cube, at, post);
                p.localPosition = alongX ? new Vector3(side * length, piece.Size.y * 0.5f, 0f) : new Vector3(0f, piece.Size.y * 0.5f, side * length);
                p.localScale = new Vector3(0.5f, piece.Size.y, 0.5f);
            }

            // La barrera a franjas amarillas y negras: se reconoce de lejos como "por aca se sale".
            for (int i = 0; i < 8; i++)
            {
                var stripe = Piece(PrimitiveType.Cube, at, Lit(i % 2 == 0 ? "franja_amarilla" : "franja_negra",
                    i % 2 == 0 ? new Color(0.95f, 0.72f, 0.02f) : new Color(0.08f, 0.08f, 0.09f)));
                float l = (i + 0.5f) / 8f * length - length * 0.5f;
                stripe.localPosition = alongX ? new Vector3(l, piece.Size.y * 0.55f, 0f) : new Vector3(0f, piece.Size.y * 0.55f, l);
                stripe.localScale = alongX ? new Vector3(length / 8f, 0.6f, piece.Size.z) : new Vector3(piece.Size.x, 0.6f, length / 8f);
            }

            var sign = Text(at, "PORTÓN 3", 3f, new Color(0.95f, 0.72f, 0.02f),
                alongX ? new Vector3(length, 1f, piece.Size.z) : new Vector3(piece.Size.x, 1f, length));
            sign.transform.localPosition += Vector3.up * (piece.Size.y - 0.2f);
        }

        static void Wagon(Transform at, Piece piece)
        {
            bool alongX = piece.Size.x >= piece.Size.z;
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            float width = Mathf.Min(piece.Size.x, piece.Size.z);
            Vector3 Along(float l, float h, float w) => alongX ? new Vector3(l, h, w) : new Vector3(w, h, l);
            var body = Piece(PrimitiveType.Cube, at, Lit("vagon", new Color(0.50f, 0.20f, 0.12f), Tex("chapa", Corrugated),
                new Vector2(length / 0.9f, 1f)));
            body.localPosition = new Vector3(0f, 0.8f + piece.Size.y * 0.45f, 0f);
            body.localScale = Along(length, piece.Size.y * 0.9f, width);
            // La puerta abierta, del lado del puerto.
            var door = Piece(PrimitiveType.Cube, at, Unlit("vagon_adentro", new Color(0.03f, 0.03f, 0.04f)));
            door.localPosition = alongX ? new Vector3(0f, 0.8f + piece.Size.y * 0.42f, -width * 0.5f - 0.01f)
                : new Vector3(width * 0.5f + 0.01f, 0.8f + piece.Size.y * 0.42f, 0f);
            door.localScale = Along(length * 0.25f, piece.Size.y * 0.7f, 0.02f);
        }

        static void Rails(Transform at, Piece piece)
        {
            bool alongX = piece.Size.x >= piece.Size.z;
            float length = Mathf.Max(piece.Size.x, piece.Size.z);
            var steel = Lit("riel", new Color(0.45f, 0.45f, 0.48f));
            var wood = Lit("durmiente", new Color(0.30f, 0.22f, 0.15f));
            foreach (float side in new[] { -0.75f, 0.75f })
            {
                var rail = Piece(PrimitiveType.Cube, at, steel);
                rail.localPosition = alongX ? new Vector3(0f, 0.12f, side) : new Vector3(side, 0.12f, 0f);
                rail.localScale = alongX ? new Vector3(length, 0.12f, 0.1f) : new Vector3(0.1f, 0.12f, length);
            }

            for (float l = -length * 0.5f; l < length * 0.5f; l += 0.9f)
            {
                var sleeper = Piece(PrimitiveType.Cube, at, wood);
                sleeper.localPosition = alongX ? new Vector3(l, 0.04f, 0f) : new Vector3(0f, 0.04f, l);
                sleeper.localScale = alongX ? new Vector3(0.25f, 0.08f, 2.4f) : new Vector3(2.4f, 0.08f, 0.25f);
            }
        }

        /// <summary>El piso de cada sector, con su nombre pintado: se sabe donde se esta sin mirar el mapa.</summary>
        static void FloorPatch(Transform at, Piece piece)
        {
            var sector = (ArenaLayout.PortSector)piece.Variant;
            Material material;
            switch (sector)
            {
                case ArenaLayout.PortSector.Muelle:
                    material = Lit("piso_muelle", new Color(0.50f, 0.38f, 0.26f), Tex("tablones", Planks),
                        new Vector2(piece.Size.x / 3f, piece.Size.z / 3f));
                    break;
                case ArenaLayout.PortSector.Playon:
                    material = Lit("piso_playon", new Color(0.30f, 0.30f, 0.32f), Tex("asfalto", Asphalt),
                        new Vector2(piece.Size.x / 4f, piece.Size.z / 4f));
                    break;
                case ArenaLayout.PortSector.Capo:
                    material = Lit("piso_capo", new Color(0.62f, 0.30f, 0.24f), Tex("hormigon_tex", Concrete),
                        new Vector2(piece.Size.x / 3f, piece.Size.z / 3f));
                    break;
                default:
                    material = Lit("piso_hormigon", new Color(0.62f, 0.62f, 0.64f), Tex("hormigon_tex", Concrete),
                        new Vector2(piece.Size.x / 4f, piece.Size.z / 4f));
                    break;
            }

            var top = Piece(PrimitiveType.Quad, at, material);
            top.localPosition = new Vector3(0f, piece.Size.y, 0f);
            top.localRotation = Quaternion.Euler(90f, 0f, 0f);
            top.localScale = new Vector3(piece.Size.x, piece.Size.z, 1f);

            if (sector == ArenaLayout.PortSector.Playon)
            {
                // Lineas de estacionamiento amarillas.
                bool alongX = piece.Size.x >= piece.Size.z;
                float length = Mathf.Max(piece.Size.x, piece.Size.z);
                for (float l = -length * 0.5f + 2f; l < length * 0.5f - 1f; l += 5.5f)
                {
                    var line = Piece(PrimitiveType.Quad, at, Unlit("linea_amarilla", new Color(0.85f, 0.65f, 0.05f)));
                    line.localPosition = alongX ? new Vector3(l, piece.Size.y + 0.01f, 0f) : new Vector3(0f, piece.Size.y + 0.01f, l);
                    line.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    line.localScale = alongX ? new Vector3(0.15f, piece.Size.z * 0.5f, 1f) : new Vector3(piece.Size.x * 0.5f, 0.15f, 1f);
                }
            }

            // El nombre pintado en el piso, grande y apagado.
            var go = new GameObject("Nombre");
            go.transform.SetParent(at, false);
            go.transform.localPosition = new Vector3(0f, piece.Size.y + 0.02f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = ArenaLayout.SectorName(sector);
            tmp.fontSize = sector == ArenaLayout.PortSector.Capo ? 9f : 12f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.color = new Color(0.96f, 0.91f, 0.82f, 0.18f);
            tmp.rectTransform.sizeDelta = new Vector2(piece.Size.x, piece.Size.z);
        }

        static void Crate(Transform at, Piece piece)
        {
            Box(at, piece.Size, Lit("cajon", new Color(0.62f, 0.46f, 0.28f), Tex("tablones", Planks), Vector2.one), 0f);
            var strap = Lit("cajon_fleje", new Color(0.18f, 0.16f, 0.14f));
            foreach (float y in new[] { 0.2f, 0.8f })
            {
                var band = Piece(PrimitiveType.Cube, at, strap);
                band.localPosition = new Vector3(0f, piece.Size.y * y, 0f);
                band.localScale = new Vector3(piece.Size.x + 0.04f, 0.08f, piece.Size.z + 0.04f);
            }
        }

        // ── Utilidades ────────────────────────────────────────────────────────────────────────

        static void Box(Transform at, Vector3 size, Material material, float lift, float tilingX = 0f)
        {
            var box = Piece(PrimitiveType.Cube, at, material);
            box.localPosition = new Vector3(0f, lift + size.y * 0.5f, 0f);
            box.localScale = size;
            box.GetComponent<MeshFilter>().sharedMesh = ScaledCube(size);
        }

        static readonly Dictionary<Vector3Int, Mesh> s_Cubes = new Dictionary<Vector3Int, Mesh>();

        /// <summary>
        /// Un cubo de lado 1 (se escala igual que el de Unity) con las UV a escala de la pieza.
        /// </summary>
        /// <remarks>
        /// <para>El cubo de Unity pone la textura entera en cada cara. El tiling de cada pieza esta
        /// pensado para el frente (largo por alto), asi que en el cubo comun las ocho ondas de
        /// chapa de un galpon de 10 m quedaban apretadas en la punta de 40 cm, y el techo era un
        /// estiron.</para>
        ///
        /// <para>Aca el frente queda igual que antes (0 a 1 a lo largo y a lo alto) y las otras
        /// caras miden con la misma vara: lo horizontal en fracciones del largo y lo vertical en
        /// fracciones del alto. La textura tiene el mismo tamano en metros en las seis caras.</para>
        /// </remarks>
        static Mesh ScaledCube(Vector3 size)
        {
            var key = Vector3Int.RoundToInt(size * 20f);
            if (s_Cubes.TryGetValue(key, out var cached) && cached != null) return cached;

            float length = Mathf.Max(0.01f, Mathf.Max(size.x, size.z));
            float height = Mathf.Max(0.01f, size.y);
            // Cuanto de una unidad de UV es cada eje de la pieza.
            float ux = size.x / length, uz = size.z / length, uy = 1f;
            // En el techo, la profundidad se mide con la vara del alto (es la otra direccion del tile).
            float vxTop = size.x / height, vzTop = size.z / height;
            bool alongX = size.x >= size.z;

            var vertices = new List<Vector3>(24);
            var normals = new List<Vector3>(24);
            var uvs = new List<Vector2>(24);
            var triangles = new List<int>(36);

            void Face(Vector3 normal, Vector3 right, Vector3 up, float uSpan, float vSpan)
            {
                int start = vertices.Count;
                var centre = normal * 0.5f;
                vertices.Add(centre - right * 0.5f - up * 0.5f);
                vertices.Add(centre + right * 0.5f - up * 0.5f);
                vertices.Add(centre + right * 0.5f + up * 0.5f);
                vertices.Add(centre - right * 0.5f + up * 0.5f);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(uSpan, 0f));
                uvs.Add(new Vector2(uSpan, vSpan));
                uvs.Add(new Vector2(0f, vSpan));
                for (int i = 0; i < 4; i++) normals.Add(normal);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
                triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
            }

            // Las cuatro paredes: lo horizontal a lo largo de la cara, lo vertical hacia arriba.
            Face(Vector3.forward, Vector3.left, Vector3.up, ux, uy);
            Face(Vector3.back, Vector3.right, Vector3.up, ux, uy);
            Face(Vector3.right, Vector3.forward, Vector3.up, uz, uy);
            Face(Vector3.left, Vector3.back, Vector3.up, uz, uy);
            // Techo y piso: el largo sigue en U, la profundidad va en V.
            if (alongX)
            {
                Face(Vector3.up, Vector3.right, Vector3.forward, ux, vzTop);
                Face(Vector3.down, Vector3.right, Vector3.back, ux, vzTop);
            }
            else
            {
                Face(Vector3.up, Vector3.forward, Vector3.left, uz, vxTop);
                Face(Vector3.down, Vector3.forward, Vector3.right, uz, vxTop);
            }

            var mesh = new Mesh { name = "Arena_Cubo", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            s_Cubes[key] = mesh;
            return mesh;
        }

        static TextMeshPro Text(Transform at, string content, float size, Color colour, Vector3 pieceSize)
        {
            // Del lado que mira al centro de la cancha no se sabe; se ponen dos, uno por cara.
            TextMeshPro first = null;
            bool alongX = pieceSize.x >= pieceSize.z;
            foreach (float side in new[] { -1f, 1f })
            {
                var go = new GameObject("Texto");
                go.transform.SetParent(at, false);
                float depth = (alongX ? pieceSize.z : pieceSize.x) * 0.5f + 0.02f;
                go.transform.localPosition = alongX
                    ? new Vector3(0f, pieceSize.y * 0.5f, side * depth)
                    : new Vector3(side * depth, pieceSize.y * 0.5f, 0f);
                go.transform.localRotation = alongX
                    ? Quaternion.Euler(0f, side > 0f ? 180f : 0f, 0f)
                    : Quaternion.Euler(0f, side > 0f ? -90f : 90f, 0f);
                var tmp = go.AddComponent<TextMeshPro>();
                tmp.text = content;
                tmp.fontSize = size;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.enableWordWrapping = false;
                tmp.color = colour;
                tmp.rectTransform.sizeDelta = new Vector2(Mathf.Max(pieceSize.x, pieceSize.z), pieceSize.y);
                if (first == null) first = tmp;
            }

            return first;
        }

        internal static Transform Piece(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            go.transform.SetParent(parent, false);

            // Nada de cubos con filo: bordes redondeados, en metros, cuando ya tenga su escala.
            if (type == PrimitiveType.Cube) go.AddComponent<ClientRoundedBox>();
            return go.transform;
        }

        /// <summary>Una pieza redondeada con bisel y angostamiento a medida (carrocerias, cabinas).</summary>
        static Transform Rounded(Transform parent, Material material, Vector3 position, Vector3 size, float radius,
            float taper = 1f)
        {
            var t = Piece(PrimitiveType.Cube, parent, material);
            var box = t.GetComponent<ClientRoundedBox>();
            box.Radius = radius;
            box.Taper = taper;
            t.localPosition = position;
            t.localScale = size;
            return t;
        }

        /// <summary>Una rueda: cubierta, llanta y tapa, mirando para el costado.</summary>
        static void Wheel(Transform parent, Vector3 position, float diameter, float width, Quaternion sideways, Color rim)
        {
            var tyre = Piece(PrimitiveType.Cylinder, parent, Lit("goma", new Color(0.07f, 0.07f, 0.08f)));
            tyre.localPosition = position;
            tyre.localRotation = sideways;
            tyre.localScale = new Vector3(diameter, width * 0.5f, diameter);
            var hub = Piece(PrimitiveType.Cylinder, parent, Lit("llanta" + ColorUtility.ToHtmlStringRGB(rim), rim));
            hub.localPosition = position;
            hub.localRotation = sideways;
            hub.localScale = new Vector3(diameter * 0.58f, width * 0.5f + 0.012f, diameter * 0.58f);
            var cap = Piece(PrimitiveType.Cylinder, parent, Lit("tapa_rueda", new Color(0.85f, 0.86f, 0.88f)));
            cap.localPosition = position;
            cap.localRotation = sideways;
            cap.localScale = new Vector3(diameter * 0.22f, width * 0.5f + 0.02f, diameter * 0.22f);
        }

        /// <summary>Un faro: un disco que brilla, sin luz de verdad (serian cientos).</summary>
        static void Lamp(Transform parent, Vector3 position, Quaternion facing, float size, Color colour, string key)
        {
            var lamp = Piece(PrimitiveType.Sphere, parent, Unlit(key, colour));
            lamp.localPosition = position;
            lamp.localRotation = facing;
            lamp.localScale = new Vector3(size, size * 0.7f, size * 0.35f);
        }

        static Material Brick() => Lit("ladrillo", Color.white, Tex("ladrillo", Bricks), new Vector2(3f, 2f));

        /// <summary>
        /// Ladrillo con el tiling del tamano de la pared: un tile cada 1,5 m de largo y 1 m de alto,
        /// asi el ladrillo mide lo mismo en un paredon largo que en uno corto.
        /// </summary>
        static Material Brick(float length, float height) =>
            Lit("ladrillo", Color.white, Tex("ladrillo", Bricks),
                new Vector2(Mathf.Max(1f, Mathf.Round(length / 1.5f)), Mathf.Max(1f, Mathf.Round(height))));

        /// <summary>
        /// Un material iluminado del color y la textura pedidos, cacheado por nombre. Parte de un
        /// URP/Lit de la escena; si no hay, cae al material sin luz de las zonas.
        /// </summary>
        internal static Material Lit(string key, Color colour, Texture2D texture = null, Vector2 tiling = default)
        {
            string cacheKey = key + (tiling == default ? string.Empty : tiling.ToString());
            if (s_Materials.TryGetValue(cacheKey, out var cached) && cached != null) return cached;

            var template = Template();
            var material = template != null ? new Material(template) : ClientZoneVisuals.BuildMaterial(colour);
            material.name = "Arena_" + key;
            foreach (var p in new[] { "_BaseColor", "_Color" })
            {
                if (material.HasProperty(p)) material.SetColor(p, colour);
            }

            foreach (var p in new[] { "_BaseMap", "_MainTex" })
            {
                if (!material.HasProperty(p)) continue;
                material.SetTexture(p, texture != null ? texture : Texture2D.whiteTexture);
                material.SetTextureScale(p, tiling == default ? Vector2.one : tiling);
            }

            // El relieve: el mapa de normales que se armo junto con la textura. URP lo lee con el
            // mismo tiling que la base.
            if (texture != null && s_Normals.TryGetValue(texture, out var normal) && normal != null &&
                material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap", normal);
                if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }

            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", SmoothnessFor(key));

            // El sombreado de la casa: el escenario con la misma luz toon que los personajes.
            material = ClientToonPaint.Toonify(material, rim: false);
            s_Materials[cacheKey] = material;
            return material;
        }

        internal static Material Unlit(string key, Color colour)
        {
            if (s_Materials.TryGetValue(key, out var cached) && cached != null) return cached;
            var material = ClientZoneVisuals.BuildMaterial(colour);
            s_Materials[key] = material;
            return material;
        }

        /// <summary>
        /// Un URP/Lit limpio: el shader sale de un material que ya este cargado (asi seguro esta
        /// en el build, cosa que un <c>Shader.Find</c> no garantiza), pero el material es nuevo.
        /// </summary>
        /// <remarks>
        /// Antes se copiaba el primer material URP/Lit que apareciera, con todas sus propiedades.
        /// El orden de <c>FindObjectsByType</c> no esta garantizado y con la partida armada uno de
        /// los primeros era la cabeza del arquero, con emision cian: las 210 piezas del puerto
        /// salian brillando de un solo color verde agua, y de noche la emision tapa la textura.
        /// </remarks>
        static Material Template()
        {
            if (s_Template != null) return s_Template;
            Shader lit = null;
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null) continue;
                if (material.shader.name == "Universal Render Pipeline/Lit")
                {
                    lit = material.shader;
                    break;
                }
            }

            if (lit == null) lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return null;

            // Opaco, flujo metalico, sin emision ni mapas: lo que cada pieza necesita lo pone Lit().
            s_Template = new Material(lit) { name = "Arena_Plantilla", hideFlags = HideFlags.HideAndDontSave };
            s_Template.SetColor("_EmissionColor", Color.black);
            s_Template.DisableKeyword("_EMISSION");
            if (s_Template.HasProperty("_Metallic")) s_Template.SetFloat("_Metallic", 0f);
            return s_Template;
        }

        // ── Texturas ──────────────────────────────────────────────────────────────────────────

        static readonly Dictionary<string, Texture2D> s_Textures = new Dictionary<string, Texture2D>();

        static Texture2D Tex(string key, System.Func<int, int, Color> pixel, int size = TexSize)
        {
            if (s_Textures.TryGetValue(key, out var cached) && cached != null) return cached;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Arena_" + key,
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = pixel(x, y);
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            s_Textures[key] = texture;
            s_Normals[texture] = NormalFromLuma(key, pixels, size, ReliefFor(key));
            return texture;
        }


    }
}
