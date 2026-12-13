using System.Collections.Generic;
using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// El plano de la arena de cada modo, como funcion pura: que piezas van, donde y de que
    /// tamano. Sin escena, sin NavMesh y sin red, para que servidor y cliente lleguen al mismo
    /// plano por su cuenta y para poder testearlo.
    /// </summary>
    /// <remarks>
    /// <para>Cada modo tiene el mapa que su juego necesita:</para>
    /// <list type="bullet">
    /// <item><b>Futbol — El Estadio.</b> Cancha abierta, sin nada en el medio: la pelota necesita
    /// espacio para rodar y los arcos tienen que verse de punta a punta. Vallas de publicidad en el
    /// borde y tribunas atras.</item>
    /// <item><b>Todos contra todos — El Potrero.</b> Cobertura repartida para pelear a distancia y
    /// cortar lineas de tiro: autos abandonados, paredones bajos, tachos, arboles y el kiosco.</item>
    /// <item><b>Extraccion — El Puerto.</b> Por sectores, cada uno con su forma de pelear: el
    /// muelle abierto, el laberinto de contenedores, los galpones con dos puertas, el playon de
    /// camiones y, en el medio, el galpon del Capo con el mejor botin. Tres salidas con nombre (el
    /// porton, la lancha y el tren) y pasillos en cruz siempre libres, para que ninguna quede
    /// encerrada.</item>
    /// </list>
    ///
    /// <para>Todo lo solido se mantiene lejos de los puntos que el juego necesita libres (donde
    /// aparecen los jugadores, los enemigos, el Referi y los arcos). El azar es una semilla fija
    /// por modo: el mismo mapa en cada partida y en cada maquina.</para>
    /// </remarks>
    public static class ArenaLayout
    {
        public enum Kind : byte
        {
            Floor,
            Wall,
            Stand,
            AdBoard,
            Bench,
            CornerFlag,
            Car,
            LowWall,
            Barrel,
            Tree,
            Kiosk,
            Container,
            Crane,
            Pallet,
            Lamp,
            // El puerto por sectores.
            Shed,
            Ship,
            Gangway,
            Bollard,
            Truck,
            Gate,
            Wagon,
            Rails,
            Sign,
            FloorPatch,
            Crate,
        }

        /// <summary>Una pieza del mapa. <see cref="Position"/> es el centro de su base.</summary>
        public struct Piece
        {
            public Kind Kind;
            public Vector3 Position;
            public Vector3 Size;
            public float Yaw;

            /// <summary>Si bloquea el paso (y entra en la navegacion como obstaculo).</summary>
            public bool Solid;

            /// <summary>Para elegir color o variante sin tirar otro numero al azar.</summary>
            public int Variant;
        }

        /// <summary>Radio libre alrededor de cada punto que el juego necesita.</summary>
        public const float KeepClearRadius = 3.5f;

        /// <summary>Espesor de los paredones del borde.</summary>
        public const float WallThickness = 1f;

        /// <summary>
        /// El plano completo. <paramref name="min"/> y <paramref name="max"/> son las esquinas de
        /// la zona jugable (las paredes van por fuera); <paramref name="floorY"/> la altura del piso.
        /// </summary>
        public static List<Piece> Generate(GameMode mode, Vector3 min, Vector3 max, float floorY,
            IReadOnlyList<Vector3> keepClear)
        {
            var pieces = new List<Piece>();
            var random = new System.Random(4321 + (int)mode * 7919);

            min.y = max.y = floorY;
            var size = max - min;
            var centre = (min + max) * 0.5f;

            // El piso, del ancho de la zona mas las paredes: afuera no queda nada caminable.
            pieces.Add(new Piece
            {
                Kind = Kind.Floor,
                Position = new Vector3(centre.x, floorY - 0.5f, centre.z),
                Size = new Vector3(size.x + WallThickness * 2f, 0.5f, size.z + WallThickness * 2f),
                Solid = false,
            });

            float wallHeight = mode == GameMode.Football ? 1.2f : mode == GameMode.Extraction ? 4.5f : 3.2f;
            AddPerimeter(pieces, min, max, floorY, wallHeight, mode == GameMode.Football ? Kind.AdBoard : Kind.Wall);

            switch (mode)
            {
                case GameMode.Football:
                    Stadium(pieces, min, max, floorY);
                    break;
                case GameMode.Extraction:
                    Port(pieces, random, min, max, floorY, keepClear);
                    break;
                default:
                    Potrero(pieces, random, min, max, floorY, keepClear);
                    break;
            }

            return pieces;
        }

        static void AddPerimeter(List<Piece> pieces, Vector3 min, Vector3 max, float y, float height, Kind kind)
        {
            float t = WallThickness;
            var size = max - min;
            var centre = (min + max) * 0.5f;

            // Tramos de a ~6 m, asi cada uno puede tener su color o su cartel.
            void Run(Vector3 from, Vector3 to, bool alongX)
            {
                float length = Vector3.Distance(from, to);
                int count = Mathf.Max(1, Mathf.RoundToInt(length / 6f));
                for (int i = 0; i < count; i++)
                {
                    var at = Vector3.Lerp(from, to, (i + 0.5f) / count);
                    pieces.Add(new Piece
                    {
                        Kind = kind,
                        Position = new Vector3(at.x, y, at.z),
                        Size = alongX ? new Vector3(length / count, height, t) : new Vector3(t, height, length / count),
                        Solid = true,
                        Variant = i,
                    });
                }
            }

            float hx = size.x * 0.5f + t * 0.5f;
            float hz = size.z * 0.5f + t * 0.5f;
            Run(new Vector3(min.x - t, y, centre.z - hz), new Vector3(max.x + t, y, centre.z - hz), true);
            Run(new Vector3(min.x - t, y, centre.z + hz), new Vector3(max.x + t, y, centre.z + hz), true);
            Run(new Vector3(centre.x - hx, y, min.z), new Vector3(centre.x - hx, y, max.z), false);
            Run(new Vector3(centre.x + hx, y, min.z), new Vector3(centre.x + hx, y, max.z), false);
        }

        // ── El Estadio ────────────────────────────────────────────────────────────────────────

        static void Stadium(List<Piece> pieces, Vector3 min, Vector3 max, float y)
        {
            // Tribunas de tres escalones alrededor, por fuera: decorado, no se pisan.
            var size = max - min;
            var centre = (min + max) * 0.5f;
            for (int tier = 0; tier < 3; tier++)
            {
                float back = WallThickness + 1.5f + tier * 2.2f;
                float h = 1.6f + tier * 1.6f;
                pieces.Add(Stand(new Vector3(centre.x, y, min.z - back), new Vector3(size.x + back * 2f, h, 2.2f), tier));
                pieces.Add(Stand(new Vector3(centre.x, y, max.z + back), new Vector3(size.x + back * 2f, h, 2.2f), tier));
                pieces.Add(Stand(new Vector3(min.x - back, y, centre.z), new Vector3(2.2f, h, size.z + back * 2f), tier));
                pieces.Add(Stand(new Vector3(max.x + back, y, centre.z), new Vector3(2.2f, h, size.z + back * 2f), tier));
            }

            // Banderines del corner, adentro de cada esquina.
            foreach (var corner in new[]
                     {
                         new Vector3(min.x + 0.6f, y, min.z + 0.6f), new Vector3(max.x - 0.6f, y, min.z + 0.6f),
                         new Vector3(min.x + 0.6f, y, max.z - 0.6f), new Vector3(max.x - 0.6f, y, max.z - 0.6f),
                     })
            {
                pieces.Add(new Piece { Kind = Kind.CornerFlag, Position = corner, Size = new Vector3(0.1f, 1.6f, 0.1f) });
            }

            // Los bancos de suplentes, contra uno de los lados largos, por fuera de la valla.
            bool longX = size.x >= size.z;
            for (int i = -1; i <= 1; i += 2)
            {
                var at = longX
                    ? new Vector3(centre.x + i * 4f, y, min.z - WallThickness - 0.8f)
                    : new Vector3(min.x - WallThickness - 0.8f, y, centre.z + i * 4f);
                pieces.Add(new Piece
                {
                    Kind = Kind.Bench, Position = at, Size = longX ? new Vector3(4f, 2f, 1.2f) : new Vector3(1.2f, 2f, 4f),
                    Yaw = 0f, Variant = i < 0 ? 0 : 1,
                });
            }
        }

        static Piece Stand(Vector3 at, Vector3 size, int tier) =>
            new Piece { Kind = Kind.Stand, Position = at, Size = size, Variant = tier };

        // ── El Potrero ────────────────────────────────────────────────────────────────────────

        static void Potrero(List<Piece> pieces, System.Random random, Vector3 min, Vector3 max, float y,
            IReadOnlyList<Vector3> keepClear)
        {
            var placed = new List<(Vector3 at, float radius)>();

            // El kiosco, cerca del medio pero corrido: el medio queda para el Referi.
            var centre = (min + max) * 0.5f;
            TryPlace(pieces, placed, keepClear, min, max, new Piece
            {
                Kind = Kind.Kiosk, Position = centre + new Vector3(6f, 0f, 5f), Size = new Vector3(3f, 2.8f, 3f), Solid = true,
            });

            Scatter(pieces, placed, random, min, max, y, keepClear, spacing: 7f, fill: 0.55f, pick: r =>
            {
                int roll = r.Next(100);
                if (roll < 30) return (Kind.Car, new Vector3(1.9f, 1.5f, 4.2f), true);
                if (roll < 58) return (Kind.LowWall, new Vector3(4f, 1.2f, 0.5f), true);
                if (roll < 78) return (Kind.Barrel, new Vector3(0.8f, 1.1f, 0.8f), true);
                return (Kind.Tree, new Vector3(0.7f, 4.5f, 0.7f), true);
            });
        }

        // ── El Puerto ─────────────────────────────────────────────────────────────────────────

        /// <summary>Los barrios del puerto. Cada uno juega distinto: eso es lo que da ganas de moverse.</summary>
        public enum PortSector : byte
        {
            /// <summary>Los pasillos en cruz que unen todo. Siempre libres.</summary>
            Pasillo,

            /// <summary>Abierto, con bitas y gruas: se ve todo y te ven todos. La lancha sale de aca.</summary>
            Muelle,

            /// <summary>El laberinto: pasillos angostos, emboscadas, poca vista.</summary>
            Contenedores,

            /// <summary>Dos galpones con dos puertas cada uno: se pelea adentro, se sale por la otra.</summary>
            Galpones,

            /// <summary>El playon de camiones: abierto, cobertura alta y suelta. El porton esta aca.</summary>
            Playon,

            /// <summary>El galpon del Capo, en el medio: el mejor botin, cuatro puertas, y todos lo saben.</summary>
            Capo,
        }

        /// <summary>Una salida con nombre propio: el jugador sabe adonde ir cuando se abre.</summary>
        public struct PortExit
        {
            public string Name;
            public Vector3 Position;
        }

        /// <summary>
        /// El puerto en coordenadas propias: <c>u</c> a lo largo del lado largo y <c>v</c> a lo
        /// ancho, desde el centro. Asi el plano es el mismo sin importar como este orientada la zona.
        /// </summary>
        readonly struct PortFrame
        {
            public readonly Vector3 Centre;
            public readonly float L, W, Y;
            public readonly bool LongX;

            /// <summary>Medio ancho de los pasillos en cruz.</summary>
            public float Corridor => 2.2f;

            /// <summary>Medio largo y medio ancho del galpon del Capo.</summary>
            public float CapoU => Mathf.Min(8f, L * 0.14f);
            public float CapoV => Mathf.Min(5.5f, W * 0.16f);

            public PortFrame(Vector3 min, Vector3 max, float y)
            {
                var size = max - min;
                Centre = (min + max) * 0.5f;
                LongX = size.x >= size.z;
                L = LongX ? size.x : size.z;
                W = LongX ? size.z : size.x;
                Y = y;
            }

            public Vector3 At(float u, float v) =>
                LongX ? new Vector3(Centre.x + u, Y, Centre.z + v) : new Vector3(Centre.x + v, Y, Centre.z + u);

            public Vector3 Size(float su, float height, float sv) =>
                LongX ? new Vector3(su, height, sv) : new Vector3(sv, height, su);

            public void ToLocal(Vector3 p, out float u, out float v)
            {
                u = LongX ? p.x - Centre.x : p.z - Centre.z;
                v = LongX ? p.z - Centre.z : p.x - Centre.x;
            }
        }

        /// <summary>En que sector del puerto cae un punto.</summary>
        public static PortSector SectorAt(Vector3 min, Vector3 max, Vector3 point)
        {
            var f = new PortFrame(min, max, 0f);
            f.ToLocal(point, out float u, out float v);
            if (Mathf.Abs(u) <= f.CapoU && Mathf.Abs(v) <= f.CapoV) return PortSector.Capo;
            if (Mathf.Abs(u) < f.Corridor || Mathf.Abs(v) < f.Corridor) return PortSector.Pasillo;
            if (v > 0f) return u < 0f ? PortSector.Muelle : PortSector.Contenedores;
            return u < 0f ? PortSector.Galpones : PortSector.Playon;
        }

        /// <summary>El nombre que ve el jugador.</summary>
        public static string SectorName(PortSector sector)
        {
            switch (sector)
            {
                case PortSector.Muelle: return "EL MUELLE";
                case PortSector.Contenedores: return "LOS CONTENEDORES";
                case PortSector.Galpones: return "LOS GALPONES";
                case PortSector.Playon: return "EL PLAYÓN";
                case PortSector.Capo: return "EL GALPÓN DEL CAPO";
                default: return "LOS PASILLOS";
            }
        }

        /// <summary>La caja (en mundo) de un sector, ya sin los pasillos ni el galpon del medio.</summary>
        public static void SectorBox(Vector3 min, Vector3 max, PortSector sector, out Vector3 a, out Vector3 b)
        {
            var f = new PortFrame(min, max, min.y);
            float c = f.Corridor + 0.5f, hu = f.L * 0.5f - 1.5f, hv = f.W * 0.5f - 1.5f;
            float u0, u1, v0, v1;
            switch (sector)
            {
                case PortSector.Capo: u0 = -f.CapoU + 1f; u1 = f.CapoU - 1f; v0 = -f.CapoV + 1f; v1 = f.CapoV - 1f; break;
                case PortSector.Muelle: u0 = -hu; u1 = -c; v0 = c; v1 = hv; break;
                case PortSector.Contenedores: u0 = c; u1 = hu; v0 = c; v1 = hv; break;
                case PortSector.Galpones: u0 = -hu; u1 = -c; v0 = -hv; v1 = -c; break;
                case PortSector.Playon: u0 = c; u1 = hu; v0 = -hv; v1 = -c; break;
                default: u0 = -hu; u1 = hu; v0 = -f.Corridor; v1 = f.Corridor; break;
            }

            var p = f.At(u0, v0);
            var q = f.At(u1, v1);
            a = Vector3.Min(p, q);
            b = Vector3.Max(p, q);
        }

        /// <summary>Las tres salidas del puerto: el porton, la lancha y el tren.</summary>
        public static PortExit[] PortExits(Vector3 min, Vector3 max, float floorY)
        {
            var f = new PortFrame(min, max, floorY);
            return new[]
            {
                new PortExit { Name = "EL PORTÓN", Position = f.At(f.L * 0.3f, -f.W * 0.5f + 3f) },
                new PortExit { Name = "LA LANCHA", Position = f.At(-f.L * 0.3f, f.W * 0.5f - 3f) },
                new PortExit { Name = "EL TREN", Position = f.At(-f.L * 0.5f + 3f, 0f) },
            };
        }

        /// <summary>
        /// Donde arrancan los jugadores en el puerto: sobre los pasillos, lejos del Capo y de las
        /// salidas. Los puntos de la escena vieja caian en cualquier lado y, como alrededor de
        /// ellos no se construye nada, dejaban galpones sin pared y el laberinto agujereado.
        /// </summary>
        public static Vector3[] PortSpawnSpots(Vector3 min, Vector3 max, float floorY)
        {
            var f = new PortFrame(min, max, floorY);
            float side = f.CapoU + 4.5f;
            return new[]
            {
                f.At(-side, 0f), f.At(side, 0f), f.At(0f, f.W * 0.4f), f.At(0f, -f.W * 0.4f),
                f.At(-f.L * 0.33f, 0f), f.At(f.L * 0.33f, 0f), f.At(f.L * 0.45f, 0f), f.At(0f, f.W * 0.25f),
            };
        }

        /// <summary>Donde aparecen los enemigos: en el medio de los sectores abiertos.</summary>
        public static Vector3[] PortNpcSpots(Vector3 min, Vector3 max, float floorY)
        {
            var spots = new List<Vector3>();
            foreach (var sector in new[] { PortSector.Muelle, PortSector.Playon })
            {
                SectorBox(min, max, sector, out var a, out var b);
                var c = (a + b) * 0.5f;
                c.y = floorY;
                spots.Add(c);
            }

            return spots.ToArray();
        }

        static void Port(List<Piece> pieces, System.Random random, Vector3 min, Vector3 max, float y,
            IReadOnlyList<Vector3> keepClear)
        {
            var f = new PortFrame(min, max, y);
            var blocks = new List<Rect>();
            float hu = f.L * 0.5f, hv = f.W * 0.5f, c = f.Corridor;

            // Las salidas tambien se dejan libres: una salida tapada por un contenedor no sirve.
            var clear = new List<Vector3>(keepClear ?? new Vector3[0]);
            var exits = PortExits(min, max, y);
            foreach (var exit in exits) clear.Add(exit.Position);

            bool Solid(Kind kind, float u, float v, float su, float h, float sv, int variant = 0,
                bool inCorridor = false, bool againstOthers = true)
            {
                var piece = new Piece
                {
                    Kind = kind, Position = f.At(u, v), Size = f.Size(su, h, sv), Solid = true, Variant = variant,
                };
                return TryPlaceRect(pieces, blocks, clear, min, max, f, piece, inCorridor, againstOthers);
            }

            // Un escalon: va pegado a otra pieza (no le pide la distancia de 1,8 m que se pide a
            // todo lo demas), pero respeta los bordes, los pasillos en cruz y las salidas.
            bool Step(Kind kind, float u, float v, float su, float h, float sv) =>
                Solid(kind, u, v, su, h, sv, random.Next(1000), false, false);

            void Decor(Kind kind, float u, float v, float su, float h, float sv, int variant = 0) =>
                pieces.Add(new Piece { Kind = kind, Position = f.At(u, v), Size = f.Size(su, h, sv), Variant = variant });

            // Pisos de cada sector: madera en el muelle, asfalto en el playon, hormigon en el Capo.
            // Son lo primero que dice "estas en otro lado", antes que cualquier cartel.
            Decor(Kind.FloorPatch, -(hu + c) * 0.5f, (hv + c) * 0.5f, hu - c, 0.04f, hv - c, (int)PortSector.Muelle);
            Decor(Kind.FloorPatch, (hu + c) * 0.5f, (hv + c) * 0.5f, hu - c, 0.04f, hv - c, (int)PortSector.Contenedores);
            Decor(Kind.FloorPatch, -(hu + c) * 0.5f, -(hv + c) * 0.5f, hu - c, 0.04f, hv - c, (int)PortSector.Galpones);
            Decor(Kind.FloorPatch, (hu + c) * 0.5f, -(hv + c) * 0.5f, hu - c, 0.04f, hv - c, (int)PortSector.Playon);
            Decor(Kind.FloorPatch, 0f, 0f, f.CapoU * 2f, 0.07f, f.CapoV * 2f, (int)PortSector.Capo);

            // ── El galpon del Capo: cuatro paredes con una puerta en cada una, justo donde
            // pasan los pasillos en cruz. Se puede cruzar el puerto por adentro.
            const float t = 0.4f, wallH = 4f, door = 4f;
            float cu = f.CapoU, cv = f.CapoV;
            float segU = cu - door * 0.5f, segV = cv - door * 0.5f;
            foreach (int side in new[] { -1, 1 })
            {
                foreach (int half in new[] { -1, 1 })
                {
                    Solid(Kind.Shed, half * (door * 0.5f + segU * 0.5f), side * cv, segU, wallH, t, 0, true, false);
                    Solid(Kind.Shed, side * cu, half * (door * 0.5f + segV * 0.5f), t, wallH, segV, 0, true, false);
                }
            }

            Decor(Kind.Sign, 0f, cv, 6f, wallH + 1.2f, t, 0);
            // Cajones en las esquinas de adentro: algo para cubrirse mientras se junta el botin.
            foreach (int su in new[] { -1, 1 })
            foreach (int sv in new[] { -1, 1 })
            {
                // Pueden rozar la franja del pasillo: adentro del galpon la linea de las puertas
                // queda libre igual, y si no, no entran entre la pared y el pasillo.
                Solid(Kind.Crate, su * cu * 0.6f, sv * cv * 0.5f, 1.4f, 1.3f, 1.4f, random.Next(1000), true);
            }

            Decor(Kind.Lamp, 0f, 0f, 0.2f, wallH + 0.5f, 0.2f);

            // ── El muelle: abierto, bitas en el borde, dos gruas y el barco amarrado afuera.
            for (float u = -hu + 3f; u < -cu - 2f; u += 5f)
            {
                Solid(Kind.Bollard, u, hv - 2f, 0.6f, 0.8f, 0.6f);
            }

            Decor(Kind.Crane, -f.L * 0.4f, hv - 4.5f, 4f, 14f, 4f, 0);
            Decor(Kind.Crane, -f.L * 0.17f, hv - 4.5f, 4f, 14f, 4f, 1);
            Decor(Kind.Ship, -f.L * 0.27f, hv + WallThickness + 3.5f, Mathf.Min(24f, f.L * 0.4f), 6f, 6f);
            Decor(Kind.Gangway, -f.L * 0.3f, hv + WallThickness * 0.5f, 1.6f, 1.4f, 3.5f);
            // Poca cobertura a proposito: un par de contenedores y pallets sueltos.
            Solid(Kind.Container, -f.L * 0.15f, (hv + c) * 0.5f - 1f, 6.1f, 2.6f, 2.45f, random.Next(1000));
            // Un cajon pegado al contenedor: de un salto al cajon y de otro al techo.
            Step(Kind.Crate, -f.L * 0.15f + 3.05f + 0.7f, (hv + c) * 0.5f - 1f, 1.4f, 1.3f, 1.4f);
            Solid(Kind.Pallet, -f.L * 0.38f, (hv + c) * 0.5f, 1.3f, 1.1f, 1.3f);
            Solid(Kind.Pallet, -f.L * 0.12f, (hv + c) * 0.5f + 1.5f, 1.3f, 1.1f, 1.3f);

            // ── Los contenedores: grilla apretada con huecos para cruzar. Pasillos de 2 m.
            const float contL = 6.1f, contW = 2.45f, aisle = 2.2f;
            int col = 0;
            // Arrancan a 1,5 m del pasillo: ahi aparecen jugadores, y alrededor no se construye.
            for (float u = c + 1.5f + contL * 0.5f; u + contL * 0.5f < hu - 1.6f; u += contL + aisle, col++)
            {
                int row = 0;
                for (float v = c + 1.5f + contW * 0.5f; v + contW * 0.5f < hv - 1.6f; v += contW + aisle, row++)
                {
                    // Un hueco cada tanto, corrido por fila: abre atajos sin armar avenidas rectas.
                    if ((col + row * 2) % 5 == 3) continue;
                    bool stacked = random.NextDouble() < 0.4;
                    bool placed = Solid(Kind.Container, u, v, contL, stacked ? 5.2f : 2.6f, contW, random.Next(1000));

                    // A la mitad de los simples, un cajon finito contra el costado largo: se sube
                    // al techo, y de techo en techo se salta (los pasillos son de 2,2 m). El cajon
                    // mide 0,9 de fondo, asi el pasillo sigue dejando pasar.
                    if (placed && !stacked && (col + row) % 2 == 0)
                    {
                        Step(Kind.Crate, u + contL * 0.25f, v - contW * 0.5f - 0.45f, 1.4f, 1.3f, 0.9f);
                    }
                }
            }

            // ── Los galpones: dos, con una puerta en cada punta. Se entra por una y se sale por la otra.
            float gu0 = -hu + 2.5f, gu1 = -cu - 2.5f;
            float gv0 = -hv + 2.5f, gv1 = -c - 1.6f;
            float shedW = (gu1 - gu0 - 3f) * 0.5f, shedD = gv1 - gv0;
            if (shedW > 4f && shedD > 5f)
            {
                for (int s = 0; s < 2; s++)
                {
                    float uc = gu0 + shedW * 0.5f + s * (shedW + 3f);
                    float vc = (gv0 + gv1) * 0.5f;
                    float seg = (shedW - 3f) * 0.5f;
                    // Paredes largas enteras; las cortas con un porton de 3 m en el medio.
                    Solid(Kind.Shed, uc - shedW * 0.5f, vc, t, wallH, shedD, s + 1, false, false);
                    Solid(Kind.Shed, uc + shedW * 0.5f, vc, t, wallH, shedD, s + 1, false, false);
                    foreach (int end in new[] { -1, 1 })
                    foreach (int half in new[] { -1, 1 })
                    {
                        Solid(Kind.Shed, uc + half * (1.5f + seg * 0.5f), vc + end * shedD * 0.5f, seg, wallH, t, s + 1, false, false);
                    }

                    // En el eje, lejos de las puertas: obliga a rodear, pero deja lugar a los dos lados.
                    Solid(Kind.Crate, uc, vc + shedD * 0.2f, 1.4f, 1.3f, 1.4f, random.Next(1000));
                    Solid(Kind.Pallet, uc, vc - shedD * 0.2f, 1.3f, 1.1f, 1.3f);

                    // Un contenedor contra la pared larga, con un cajon de escalon: un lugar alto
                    // adentro del galpon para tirar desde arriba.
                    if (shedW > 6f && shedD > 6f)
                    {
                        float wallU = uc - shedW * 0.5f + t * 0.5f;
                        if (Step(Kind.Container, wallU + 1.15f, vc, 2.3f, 2.6f, 4.2f))
                        {
                            Step(Kind.Crate, wallU + 2.3f + 0.7f, vc + 1.2f, 1.4f, 1.3f, 1.4f);
                        }
                    }
                }
            }

            // Las vias del tren, afuera de la punta: el vagon espera con la puerta abierta.
            Decor(Kind.Rails, -hu - WallThickness - 2.4f, 0f, 2.6f, 0.15f, f.W + 8f);
            Decor(Kind.Wagon, -hu - WallThickness - 2.4f, 0f, 3f, 3.6f, Mathf.Min(14f, f.W * 0.45f));

            // ── El playon: camiones estacionados en una fila, con lugar para correr entre medio.
            float rowV = -hv + 2f + 4.5f;
            int truck = 0;
            for (float u = c + 3f; u < hu - 2.5f; u += 5.5f, truck++)
            {
                if (truck % 3 == 2) continue;
                if (!Solid(Kind.Truck, u, rowV, 2.5f, 3.2f, 8f, random.Next(1000))) continue;

                // Atras del camion, escalera de palet y cajon alto: palet (1,1), cajon (2,1), techo
                // del camion (3,2). Cada escalon se sube de un salto.
                if (Step(Kind.Crate, u, rowV + 4f + 0.7f, 1.4f, 2.1f, 1.4f))
                {
                    Step(Kind.Pallet, u, rowV + 4f + 1.4f + 0.65f, 1.3f, 1.1f, 1.3f);
                }
            }

            // Tachos sueltos: lo unico que corta la vista en el medio del playon.
            Solid(Kind.Barrel, f.L * 0.18f, -c - 3.5f, 0.8f, 1.1f, 0.8f, 0);
            Solid(Kind.Barrel, f.L * 0.38f, -c - 3.5f, 0.8f, 1.1f, 0.8f, 1);
            Solid(Kind.Pallet, f.L * 0.27f, -c - 4f, 1.3f, 1.1f, 1.3f);
            Decor(Kind.Gate, f.L * 0.3f, -hv - WallThickness * 0.5f, 6f, 4.8f, WallThickness + 0.2f);

            // Faroles en los pasillos: el puerto es de noche y los pasillos se ven desde lejos.
            foreach (float k in new[] { -0.36f, -0.2f, 0.2f, 0.36f })
            {
                Decor(Kind.Lamp, k * f.L, c - 0.6f, 0.2f, 5f, 0.2f);
            }

            foreach (float k in new[] { -0.32f, 0.32f })
            {
                Decor(Kind.Lamp, c - 0.6f, k * f.W, 0.2f, 5f, 0.2f);
            }
        }

        /// <summary>La huella en planta de una pieza alineada a los ejes.</summary>
        static Rect Footprint(Vector3 position, Vector3 size) =>
            new Rect(position.x - size.x * 0.5f, position.z - size.z * 0.5f, size.x, size.z);

        /// <summary>Distancia en planta de un punto a un rectangulo (0 si esta adentro).</summary>
        public static float DistanceToRect(Rect rect, Vector3 point)
        {
            float dx = Mathf.Max(rect.xMin - point.x, 0f, point.x - rect.xMax);
            float dz = Mathf.Max(rect.yMin - point.z, 0f, point.z - rect.yMax);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Como <see cref="TryPlace"/>, pero con la huella rectangular: los contenedores y las
        /// paredes de galpon son largos y finos, y un circulo los separaria de mas.
        /// </summary>
        static bool TryPlaceRect(List<Piece> pieces, List<Rect> blocks, IReadOnlyList<Vector3> keepClear,
            Vector3 min, Vector3 max, PortFrame frame, Piece piece, bool inCorridor, bool againstOthers)
        {
            var rect = Footprint(piece.Position, piece.Size);
            if (rect.xMin < min.x + 1.5f || rect.xMax > max.x - 1.5f || rect.yMin < min.z + 1.5f || rect.yMax > max.z - 1.5f)
            {
                return false;
            }

            if (keepClear != null)
            {
                foreach (var point in keepClear)
                {
                    if (DistanceToRect(rect, point) < KeepClearRadius) return false;
                }
            }

            if (!inCorridor)
            {
                // Los pasillos en cruz: nada solido los toca, salvo las paredes del Capo (que
                // tienen la puerta justo ahi).
                frame.ToLocal(new Vector3(rect.xMin, 0f, rect.yMin), out float u0, out float v0);
                frame.ToLocal(new Vector3(rect.xMax, 0f, rect.yMax), out float u1, out float v1);
                float c = frame.Corridor;
                if (Mathf.Min(u0, u1) < c && Mathf.Max(u0, u1) > -c) return false;
                if (Mathf.Min(v0, v1) < c && Mathf.Max(v0, v1) > -c) return false;
            }

            if (againstOthers)
            {
                foreach (var other in blocks)
                {
                    float gx = Mathf.Max(other.xMin - rect.xMax, rect.xMin - other.xMax);
                    float gz = Mathf.Max(other.yMin - rect.yMax, rect.yMin - other.yMax);
                    if (Mathf.Max(gx, gz) < 1.8f) return false;
                }
            }

            blocks.Add(rect);
            pieces.Add(piece);
            return true;
        }

        // ── Colocacion ────────────────────────────────────────────────────────────────────────

        static void Scatter(List<Piece> pieces, List<(Vector3 at, float radius)> placed, System.Random random,
            Vector3 min, Vector3 max, float y, IReadOnlyList<Vector3> keepClear, float spacing, float fill,
            System.Func<System.Random, (Kind kind, Vector3 size, bool solid)> pick)
        {
            for (float x = min.x + spacing * 0.5f; x < max.x; x += spacing)
            {
                for (float z = min.z + spacing * 0.5f; z < max.z; z += spacing)
                {
                    if (random.NextDouble() > fill) continue;

                    var (kind, size, solid) = pick(random);
                    float jx = (float)(random.NextDouble() - 0.5) * spacing * 0.5f;
                    float jz = (float)(random.NextDouble() - 0.5) * spacing * 0.5f;
                    float yaw = random.Next(4) * 90f + (float)(random.NextDouble() - 0.5) * 30f;

                    TryPlace(pieces, placed, keepClear, min, max, new Piece
                    {
                        Kind = kind,
                        Position = new Vector3(x + jx, y, z + jz),
                        Size = size,
                        Yaw = yaw,
                        Solid = solid,
                        Variant = random.Next(1000),
                    });
                }
            }
        }

        /// <summary>
        /// Agrega la pieza si entra: adentro de la zona con margen, lejos de los puntos que hay
        /// que dejar libres y sin pisar otra pieza. Un circulo por pieza alcanza: el margen es
        /// generoso a proposito, para que siempre se pueda pasar entre dos.
        /// </summary>
        static bool TryPlace(List<Piece> pieces, List<(Vector3 at, float radius)> placed,
            IReadOnlyList<Vector3> keepClear, Vector3 min, Vector3 max, Piece piece)
        {
            float radius = new Vector2(piece.Size.x, piece.Size.z).magnitude * 0.5f;
            var at = piece.Position;

            if (at.x - radius < min.x + 1.5f || at.x + radius > max.x - 1.5f ||
                at.z - radius < min.z + 1.5f || at.z + radius > max.z - 1.5f)
            {
                return false;
            }

            if (keepClear != null)
            {
                foreach (var point in keepClear)
                {
                    if (FlatDistance(point, at) < KeepClearRadius + radius) return false;
                }
            }

            foreach (var (other, otherRadius) in placed)
            {
                // 2 m de pasillo como minimo entre dos piezas.
                if (FlatDistance(other, at) < radius + otherRadius + 2f) return false;
            }

            placed.Add((at, radius));
            pieces.Add(piece);
            return true;
        }

        public static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
