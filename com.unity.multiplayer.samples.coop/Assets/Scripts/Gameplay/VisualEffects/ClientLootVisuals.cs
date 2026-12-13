using System.Collections.Generic;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameState;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Dibuja el botin del modo extraccion: una pieza por pila, flotando y girando, con un haz de
    /// luz que la marca desde lejos.
    /// </summary>
    /// <remarks>
    /// <para>Del lado del cliente y de solo lectura, igual que <see cref="ClientZoneVisuals"/>:
    /// lee <see cref="NetworkGameState.Loot"/> y nunca lo escribe. Quien levanta que lo decide el
    /// servidor; aca solo hace falta que la pila se vea donde esta.</para>
    ///
    /// <para>Primitivas de Unity y materiales armados en codigo, sin assets: un cambio de asset
    /// con el Editor abierto puede no llegar al build, uno de codigo siempre llega. Las
    /// primitivas pierden su collider apenas nacen, para que el botin no frene a nadie ni se coma
    /// un proyectil.</para>
    ///
    /// <para>El haz importa mas que la pieza: la pieza es chica y la camara esta lejos, y lo que
    /// hace que alguien cruce la cancha por un bombo es verlo desde la otra punta.</para>
    /// </remarks>
    public class ClientLootVisuals : MonoBehaviour
    {
        /// <summary>Altura a la que flota la pieza sobre el piso.</summary>
        const float k_HoverHeight = 0.55f;

        /// <summary>Alto del haz de luz.</summary>
        const float k_BeamHeight = 5f;

        const float k_BeamAlpha = 0.22f;

        /// <summary>Grados por segundo que gira la pieza.</summary>
        const float k_SpinSpeed = 70f;

        static ClientLootVisuals s_Instance;

        NetworkGameState m_GameState;
        readonly Dictionary<int, GameObject> m_Live = new Dictionary<int, GameObject>();
        readonly List<int> m_Stale = new List<int>();
        readonly Dictionary<LootKind, Material> m_Solid = new Dictionary<LootKind, Material>();
        readonly Dictionary<LootKind, Material> m_Beam = new Dictionary<LootKind, Material>();

        public static void Install()
        {
            if (s_Instance != null)
            {
                return;
            }

            var host = new GameObject(nameof(ClientLootVisuals));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<ClientLootVisuals>();
        }

        void Update()
        {
            if (m_GameState == null)
            {
                m_GameState = FindAnyObjectByType<NetworkGameState>();
                if (m_GameState == null)
                {
                    ClearAll();
                    return;
                }
            }

            Sync();
        }

        void Sync()
        {
            m_Stale.Clear();
            foreach (var id in m_Live.Keys)
            {
                m_Stale.Add(id);
            }

            foreach (var loot in m_GameState.Loot)
            {
                m_Stale.Remove(loot.Id);

                if (!m_Live.TryGetValue(loot.Id, out var visual) || visual == null)
                {
                    visual = BuildVisual(loot);
                    m_Live[loot.Id] = visual;
                }

                Animate(visual, loot);
            }

            foreach (var id in m_Stale)
            {
                if (m_Live.TryGetValue(id, out var gone) && gone != null)
                {
                    Destroy(gone);
                }

                m_Live.Remove(id);
            }
        }

        GameObject BuildVisual(LootState loot)
        {
            var root = new GameObject($"Loot_{loot.Kind}_{loot.Id}");
            root.transform.position = loot.Position;

            var piece = new GameObject("Piece");
            piece.transform.SetParent(root.transform, false);
            piece.transform.localPosition = Vector3.up * k_HoverHeight;
            BuildPiece(piece.transform, loot.Kind, Solid(loot.Kind));

            // Las pilas que valen mucho tienen un haz mas ancho: se tienen que ver primero.
            bool precious = loot.Kind == LootKind.Trapo || loot.Kind == LootKind.Bolso;
            var beam = Primitive(PrimitiveType.Cylinder, root.transform, "Beam", Beam(loot.Kind));
            float width = precious ? 0.45f : 0.22f;
            beam.localScale = new Vector3(width, k_BeamHeight * 0.5f, width);
            beam.localPosition = Vector3.up * (k_BeamHeight * 0.5f);

            return root;
        }

        /// <summary>
        /// Una forma por tipo, armada con primitivas. Leerse de lejos importa mas que el detalle.
        /// </summary>
        static void BuildPiece(Transform parent, LootKind kind, Material material)
        {
            switch (kind)
            {
                case LootKind.Guita:
                    // Tres fajos apilados.
                    for (int i = 0; i < 3; i++)
                    {
                        var fajo = Primitive(PrimitiveType.Cube, parent, "Fajo", material);
                        fajo.localScale = new Vector3(0.42f, 0.1f, 0.22f);
                        fajo.localPosition = new Vector3(0f, i * 0.11f, 0f);
                        fajo.localRotation = Quaternion.Euler(0f, i * 17f, 0f);
                    }
                    break;

                case LootKind.Entradas:
                    var talonario = Primitive(PrimitiveType.Cube, parent, "Talonario", material);
                    talonario.localScale = new Vector3(0.36f, 0.06f, 0.18f);
                    talonario.localRotation = Quaternion.Euler(0f, 0f, 25f);
                    break;

                case LootKind.Camiseta:
                    var torso = Primitive(PrimitiveType.Cube, parent, "Torso", material);
                    torso.localScale = new Vector3(0.4f, 0.5f, 0.06f);
                    var mangas = Primitive(PrimitiveType.Cube, parent, "Mangas", material);
                    mangas.localScale = new Vector3(0.7f, 0.16f, 0.06f);
                    mangas.localPosition = new Vector3(0f, 0.17f, 0f);
                    break;

                case LootKind.Bombo:
                    var bombo = Primitive(PrimitiveType.Cylinder, parent, "Bombo", material);
                    bombo.localScale = new Vector3(0.6f, 0.2f, 0.6f);
                    bombo.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    break;

                case LootKind.Trapo:
                    var palo = Primitive(PrimitiveType.Cylinder, parent, "Palo", material);
                    palo.localScale = new Vector3(0.05f, 0.6f, 0.05f);
                    palo.localPosition = new Vector3(-0.35f, 0.3f, 0f);
                    var tela = Primitive(PrimitiveType.Cube, parent, "Tela", material);
                    tela.localScale = new Vector3(0.7f, 0.45f, 0.03f);
                    tela.localPosition = new Vector3(0f, 0.65f, 0f);
                    break;

                case LootKind.Bolso:
                default:
                    var bolso = Primitive(PrimitiveType.Cube, parent, "Bolso", material);
                    bolso.localScale = new Vector3(0.55f, 0.35f, 0.32f);
                    var manija = Primitive(PrimitiveType.Cube, parent, "Manija", material);
                    manija.localScale = new Vector3(0.3f, 0.06f, 0.06f);
                    manija.localPosition = new Vector3(0f, 0.22f, 0f);
                    break;
            }
        }

        static Transform Primitive(PrimitiveType type, Transform parent, string name, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;

            // Sin collider: el botin no se pisa, se levanta. Un collider aca frenaria personajes
            // y proyectiles, y del lado del cliente ademas mentiria sobre la fisica del servidor.
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                Destroy(collider);
            }

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }

            go.transform.SetParent(parent, false);
            return go.transform;
        }

        Material Solid(LootKind kind)
        {
            if (!m_Solid.TryGetValue(kind, out var material))
            {
                material = ClientZoneVisuals.BuildMaterial(ExtractionRules.ColorFor(kind));
                m_Solid[kind] = material;
            }

            return material;
        }

        Material Beam(LootKind kind)
        {
            if (!m_Beam.TryGetValue(kind, out var material))
            {
                var c = ExtractionRules.ColorFor(kind);
                material = ClientZoneVisuals.BuildMaterial(new Color(c.r, c.g, c.b, k_BeamAlpha));
                m_Beam[kind] = material;
            }

            return material;
        }

        /// <summary>Flota y gira. Cada pila con su propia fase, para que no bailen al unisono.</summary>
        static void Animate(GameObject visual, LootState loot)
        {
            var piece = visual.transform.GetChild(0);
            float phase = loot.Id * 0.73f;
            piece.localPosition = Vector3.up * (k_HoverHeight + Mathf.Sin(Time.time * 2f + phase) * 0.08f);
            piece.localRotation = Quaternion.Euler(0f, Time.time * k_SpinSpeed + phase * 57f, 0f);
        }

        void ClearAll()
        {
            foreach (var visual in m_Live.Values)
            {
                if (visual != null)
                {
                    Destroy(visual);
                }
            }

            m_Live.Clear();
        }

        void OnDestroy()
        {
            ClearAll();
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }
    }
}
