using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;

namespace VersusD.Tests.Runtime
{
    /// <summary>
    /// El mapa de cada modo: no tapa donde aparece nadie, no se sale de la zona, sale igual en
    /// servidor y cliente, y la cancha del futbol queda libre.
    /// </summary>
    public class ArenaLayoutTests
    {
        static readonly Vector3 k_Min = new Vector3(-30f, 0f, -18f);
        static readonly Vector3 k_Max = new Vector3(30f, 0f, 18f);

        static readonly List<Vector3> k_Spawns = new List<Vector3>
        {
            new Vector3(-20f, 0f, -10f), new Vector3(20f, 0f, 10f), new Vector3(0f, 0f, 12f), new Vector3(-8f, 0f, 3f),
        };

        static IEnumerable<GameMode> Modes => new[] { GameMode.Deathmatch, GameMode.Extraction, GameMode.Football };

        [Test]
        public void NothingSolidCoversASpawnPoint()
        {
            foreach (var mode in Modes)
            {
                foreach (var piece in ArenaLayout.Generate(mode, k_Min, k_Max, 0f, k_Spawns))
                {
                    if (!piece.Solid || IsBorder(piece.Kind)) continue;
                    foreach (var spawn in k_Spawns)
                    {
                        Assert.GreaterOrEqual(Clearance(piece, spawn), 2f, $"{mode}: {piece.Kind} tapa el punto {spawn}");
                    }
                }
            }
        }

        [Test]
        public void ObstaclesStayInsideThePlayArea()
        {
            foreach (var mode in Modes)
            {
                foreach (var piece in ArenaLayout.Generate(mode, k_Min, k_Max, 0f, k_Spawns))
                {
                    if (!piece.Solid || IsBorder(piece.Kind)) continue;
                    Assert.That(piece.Position.x, Is.InRange(k_Min.x, k_Max.x), $"{mode}: {piece.Kind}");
                    Assert.That(piece.Position.z, Is.InRange(k_Min.z, k_Max.z), $"{mode}: {piece.Kind}");
                }
            }
        }

        [Test]
        public void TheSameModeAlwaysGivesTheSameMap()
        {
            foreach (var mode in Modes)
            {
                var a = ArenaLayout.Generate(mode, k_Min, k_Max, 0f, k_Spawns);
                var b = ArenaLayout.Generate(mode, k_Min, k_Max, 0f, k_Spawns);
                Assert.AreEqual(a.Count, b.Count, mode.ToString());
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.AreEqual(a[i].Kind, b[i].Kind);
                    Assert.AreEqual(a[i].Position, b[i].Position);
                }
            }
        }

        [Test]
        public void EachModeHasItsOwnMap()
        {
            var potrero = ArenaLayout.Generate(GameMode.Deathmatch, k_Min, k_Max, 0f, k_Spawns);
            var puerto = ArenaLayout.Generate(GameMode.Extraction, k_Min, k_Max, 0f, k_Spawns);

            Assert.IsTrue(potrero.Exists(p => p.Kind == ArenaLayout.Kind.Car), "el potrero tiene autos");
            Assert.IsTrue(puerto.Exists(p => p.Kind == ArenaLayout.Kind.Container), "el puerto tiene contenedores");
            Assert.IsFalse(potrero.Exists(p => p.Kind == ArenaLayout.Kind.Container));
        }

        [Test]
        public void ThePitchIsOpen()
        {
            foreach (var piece in ArenaLayout.Generate(GameMode.Football, k_Min, k_Max, 0f, k_Spawns))
            {
                Assert.IsFalse(piece.Solid && !IsBorder(piece.Kind), $"hay un {piece.Kind} en la cancha");
            }
        }

        // ── El puerto por sectores ────────────────────────────────────────────────────────────

        static List<ArenaLayout.Piece> Port() => ArenaLayout.Generate(GameMode.Extraction, k_Min, k_Max, 0f, k_Spawns);

        [Test]
        public void EverySectorOfThePortHasSomethingInIt()
        {
            var found = new HashSet<ArenaLayout.PortSector>();
            foreach (var piece in Port())
            {
                if (piece.Solid && !IsBorder(piece.Kind)) found.Add(ArenaLayout.SectorAt(k_Min, k_Max, piece.Position));
            }

            foreach (var sector in new[]
                     {
                         ArenaLayout.PortSector.Muelle, ArenaLayout.PortSector.Contenedores, ArenaLayout.PortSector.Galpones,
                         ArenaLayout.PortSector.Playon, ArenaLayout.PortSector.Capo,
                     })
            {
                Assert.IsTrue(found.Contains(sector), $"{sector} quedo vacio");
            }
        }

        [Test]
        public void TheCrossCorridorsAreWalkable()
        {
            var solids = Port().FindAll(p => p.Solid && !IsBorder(p.Kind));
            // A lo largo del eje largo (z = 0) y del corto (x = 0), de punta a punta.
            for (float x = k_Min.x + 2f; x <= k_Max.x - 2f; x += 0.5f) AssertFree(solids, new Vector3(x, 0f, 0f));
            for (float z = k_Min.z + 2f; z <= k_Max.z - 2f; z += 0.5f) AssertFree(solids, new Vector3(0f, 0f, z));
        }

        [Test]
        public void EveryExitIsInsideAndClear()
        {
            var solids = Port().FindAll(p => p.Solid && !IsBorder(p.Kind));
            var exits = ArenaLayout.PortExits(k_Min, k_Max, 0f);
            Assert.AreEqual(3, exits.Length);
            foreach (var exit in exits)
            {
                Assert.That(exit.Position.x, Is.InRange(k_Min.x, k_Max.x), exit.Name);
                Assert.That(exit.Position.z, Is.InRange(k_Min.z, k_Max.z), exit.Name);
                foreach (var piece in solids)
                {
                    Assert.GreaterOrEqual(Clearance(piece, exit.Position), ArenaLayout.KeepClearRadius - 0.01f,
                        $"{piece.Kind} tapa la salida {exit.Name}");
                }
            }
        }

        [Test]
        public void ElPuertoTieneLugaresAltosALosQueSeSube()
        {
            // Algo alto (un contenedor, un camion) con un escalon pegado que se sube de un salto,
            // y del que se llega arriba de otro salto.
            var pieces = ArenaLayout.Generate(GameMode.Extraction, k_Min, k_Max, 0f, k_Spawns);
            int climbable = 0;
            foreach (var high in pieces)
            {
                if (!high.Solid || high.Size.y < 2.5f) continue;
                foreach (var step in pieces)
                {
                    if (!step.Solid || step.Size.y >= high.Size.y) continue;
                    if (high.Size.y - step.Size.y > MovementRules.MaxClimbHeight) continue;
                    if (!Touching(high, step) || !Reachable(step, pieces)) continue;
                    climbable++;
                    break;
                }
            }

            Assert.GreaterOrEqual(climbable, 3, "el puerto tiene que tener lugares altos a los que se sube");
        }

        static bool Touching(ArenaLayout.Piece a, ArenaLayout.Piece b)
        {
            float gx = Mathf.Abs(a.Position.x - b.Position.x) - (a.Size.x + b.Size.x) * 0.5f;
            float gz = Mathf.Abs(a.Position.z - b.Position.z) - (a.Size.z + b.Size.z) * 0.5f;
            return Mathf.Max(gx, gz) <= 0.05f;
        }

        /// <summary>Se sube desde el piso de un salto, o de dos con un escalon mas bajo pegado (palet, cajon alto).</summary>
        static bool Reachable(ArenaLayout.Piece step, List<ArenaLayout.Piece> pieces)
        {
            if (step.Size.y <= MovementRules.MaxClimbHeight) return true;
            foreach (var lower in pieces)
            {
                if (lower.Solid && lower.Size.y <= MovementRules.MaxClimbHeight
                    && step.Size.y - lower.Size.y <= MovementRules.MaxClimbHeight && Touching(step, lower))
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void TheCapoIsInTheMiddle()
        {
            var centre = (k_Min + k_Max) * 0.5f;
            Assert.AreEqual(ArenaLayout.PortSector.Capo, ArenaLayout.SectorAt(k_Min, k_Max, centre));
            Assert.AreEqual(ArenaLayout.PortSector.Muelle, ArenaLayout.SectorAt(k_Min, k_Max, new Vector3(-20f, 0f, 12f)));
            Assert.AreEqual(ArenaLayout.PortSector.Playon, ArenaLayout.SectorAt(k_Min, k_Max, new Vector3(20f, 0f, -12f)));
        }

        [Test]
        public void SectorBoxesStayInTheirSector()
        {
            foreach (ArenaLayout.PortSector sector in System.Enum.GetValues(typeof(ArenaLayout.PortSector)))
            {
                if (sector == ArenaLayout.PortSector.Pasillo) continue;
                ArenaLayout.SectorBox(k_Min, k_Max, sector, out var a, out var b);
                Assert.AreEqual(sector, ArenaLayout.SectorAt(k_Min, k_Max, (a + b) * 0.5f), sector.ToString());
            }
        }

        [Test]
        public void TheCapoGetsMoreAndBetterLoot()
        {
            int capo = 0;
            for (int i = 0; i < 100; i++)
            {
                if (ExtractionLogic.PickLootSector(i / 100f) == ArenaLayout.PortSector.Capo) capo++;
            }

            Assert.Greater(capo, 20, "el Capo tiene que salir mas que un quinto de las veces");
            Assert.AreNotEqual(ArenaLayout.PortSector.Pasillo, ExtractionLogic.PickLootSector(0.999f));
            // En el Capo nunca sale el botin mas barato.
            Assert.AreNotEqual(LootKind.Guita,
                ExtractionRules.RollKind(ExtractionLogic.SectorKindRoll(ArenaLayout.PortSector.Capo, 0f)));
            Assert.AreEqual(0.1f, ExtractionLogic.SectorKindRoll(ArenaLayout.PortSector.Muelle, 0.1f));
        }

        static void AssertFree(List<ArenaLayout.Piece> solids, Vector3 point)
        {
            foreach (var piece in solids)
            {
                Assert.Greater(Clearance(piece, point), 0.8f, $"{piece.Kind} corta el pasillo en {point}");
            }
        }

        /// <summary>
        /// Distancia libre entre una pieza y un punto: exacta para lo alineado a los ejes, con un
        /// circulo (que es mas conservador) para lo que esta girado.
        /// </summary>
        static float Clearance(ArenaLayout.Piece piece, Vector3 point)
        {
            if (Mathf.Abs(Mathf.Repeat(piece.Yaw, 90f)) < 0.01f)
            {
                var rect = new Rect(piece.Position.x - piece.Size.x * 0.5f, piece.Position.z - piece.Size.z * 0.5f,
                    piece.Size.x, piece.Size.z);
                return ArenaLayout.DistanceToRect(rect, point);
            }

            float radius = new Vector2(piece.Size.x, piece.Size.z).magnitude * 0.5f;
            return ArenaLayout.FlatDistance(point, piece.Position) - radius;
        }

        static bool IsBorder(ArenaLayout.Kind kind) => kind == ArenaLayout.Kind.Wall || kind == ArenaLayout.Kind.AdBoard;
    }
}
