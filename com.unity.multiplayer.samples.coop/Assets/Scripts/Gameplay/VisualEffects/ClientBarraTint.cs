using System.Collections.Generic;
using TMPro;
using Mirror;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using VersusD.Utils;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Viste a cada jugador de futbolista de su barra: camiseta del primario, mangas y medias del
    /// secundario, short oscuro, botines, bufanda y numero en la espalda, con el borde crema. A los enemigos los viste de referi: negro con borde amarillo.
    /// </summary>
    /// <remarks>
    /// <para>Del lado del cliente, en runtime y con <see cref="MaterialPropertyBlock"/>: no toca
    /// ni un material ni un prefab, asi que no hay nada que revertir y no se pelea con los pases de
    /// Editor que si los tocan. Un pase que reasigne materiales despues no borra el tinte, porque
    /// el bloque vive en el renderer y no en el material.</para>
    ///
    /// <para>La barra es la que el jugador eligio en la sala (<c>ScoreEntry.Club</c>), que el
    /// cliente encuentra en la tabla de <see cref="NetworkGameState"/> por el nombre del personaje:
    /// el personaje no sabe su numero, y un cliente remoto no conoce el connectionId de nadie.</para>
    ///
    /// <para>Con sigilo el bloque se saca: el sigilo pone al personaje translucido a traves del
    /// color del material, y un <c>_Color</c> opaco encima lo dejaria a la vista.</para>
    ///
    /// <para>Las propiedades son las del shader toon de los personajes (<c>_Color</c>,
    /// <c>_RimColor</c>), no las de URP Lit; cada una se escribe solo si el material la tiene.</para>
    /// </remarks>
    public partial class ClientBarraTint : MonoBehaviour
    {
        /// <summary>Cada cuanto se buscan vistas previas mientras hay partida (en la arena no hay).</summary>
        const float k_ScanSeconds = 0.5f;

        /// <summary>Clave de <see cref="m_Applied"/> para un enemigo: va vestido de referi.</summary>
        const int k_Referee = -2;

        /// <summary>
        /// Clave de <see cref="m_Applied"/> para un jugador visible cuya barra todavia no se sabe:
        /// va neutro, no con el material de fabrica (que trae el borde neon del estilo viejo).
        /// </summary>
        const int k_Neutral = -3;

        /// <summary>El borde de todos los jugadores: Crema (docs/ARTE.md), para despegarlos del fondo.</summary>
        static readonly Color k_PlayerRim = new Color(0.957f, 0.914f, 0.824f);

        // Los enemigos son la policia: uniforme azul marino, pantalon mas oscuro y borde celeste
        // (el del patrullero). El comisario (el jefe), con borde dorado.
        static readonly Color k_RefereeBody = new Color(0.10f, 0.15f, 0.34f);
        static readonly Color k_PolicePants = new Color(0.05f, 0.07f, 0.16f);
        static readonly Color k_RefereeRim = new Color(0.45f, 0.80f, 1f);
        static readonly Color k_ComisarioRim = new Color(1f, 0.82f, 0.20f);
        static readonly Color k_CapVisor = new Color(0.04f, 0.04f, 0.05f);

        static readonly int k_Color = Shader.PropertyToID("_Color");
        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_RimColor = Shader.PropertyToID("_RimColor");
        static readonly int k_MainTex = Shader.PropertyToID("_MainTex");
        static readonly int k_BaseMap = Shader.PropertyToID("_BaseMap");

        static ClientBarraTint s_Instance;

        NetworkGameState m_GameState;
        float m_NextScan;
        MaterialPropertyBlock m_Block;

        /// <summary>
        /// Que barra (-1 = ninguna) y que ropa (<see cref="Outfit.Key"/>) tiene aplicada cada
        /// personaje, por netId. La ropa va en la clave: comprarse algo o cambiarlo repinta.
        /// </summary>
        readonly Dictionary<uint, (int barra, int outfit, Weapon weapon, bool drawn)> m_Applied = new Dictionary<uint, (int, int, Weapon, bool)>();
        readonly List<uint> m_Gone = new List<uint>();
        readonly HashSet<uint> m_Seen = new HashSet<uint>();

        /// <summary>
        /// Los personajes que todavia no se vistieron, ocultos, y desde cuando. Al cargar la arena
        /// se veia el modelo de fabrica (y el policia sin su cabeza) hasta que llegaban los datos
        /// para vestirlo. Con tope: un personaje invisible es peor que uno mal vestido.
        /// </summary>
        readonly Dictionary<uint, float> m_Veiled = new Dictionary<uint, float>();
        readonly List<Renderer> m_VeilRenderers = new List<Renderer>(32);
        const float k_VeilMaxSeconds = 3f;

        public static void Install()
        {
            if (s_Instance != null)
            {
                return;
            }

            var host = new GameObject(nameof(ClientBarraTint));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<ClientBarraTint>();
        }

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
        }

        /// <summary>
        /// Cada frame y en LateUpdate, no cada medio segundo: un modelo que se activa (el que
        /// elegis en la seleccion, uno que respawnea) se dibujaba hasta medio segundo con el
        /// material de fabrica y despues cambiaba, que se ve como "aparece el viejo y despues el
        /// nuevo". En LateUpdate corre despues de que la pantalla lo prendio y antes del render,
        /// asi el primer frame que se ve ya sale vestido. El costo lo paga lo que ya esta
        /// aplicado: la clave no cambia y se saltea.
        /// </summary>
        void LateUpdate()
        {
            // Los modelos de la eleccion de personaje no son de red: van aparte. Recorrer los
            // Animator de la escena es lo unico caro, y en la arena no hay vistas previas.
            if (m_GameState == null || Time.unscaledTime >= m_NextScan)
            {
                if (m_GameState != null) m_NextScan = Time.unscaledTime + k_ScanSeconds;
                DressPreviews();
            }

            if (!NetworkClient.active)
            {
                return;
            }

            if (m_GameState == null)
            {
                m_GameState = FindAnyObjectByType<NetworkGameState>();
                if (m_GameState == null)
                {
                    m_Applied.Clear();
                    VeilUndressed();
                    return;
                }
            }

            Scan();
        }

        void Scan()
        {
            m_Seen.Clear();

            foreach (var character in ClientCharacters.All)
            {
                if (character == null) continue;

                var identity = character.netIdentity;
                uint id = identity.netId;
                m_Seen.Add(id);

                // Los enemigos van de referi; los jugadores con la camiseta de su barra y su
                // numero. La clave junta barra y numero, asi un cambio de cualquiera repinta.
                int barra = -1, number = 0;
                int wanted = character.IsNpc ? k_Referee
                    : character.IsStealthy ? -1
                    : (barra = BarraIndexFor(identity, out number)) < 0 ? k_Neutral
                    : barra * 1000 + number;
                var outfit = character.IsNpc ? default : character.Outfit;
                // El arma en la mano tambien repinta: se gana al entrar y se pierde al caer.
                // Los policias armados tambien la muestran, siempre en la mano.
                var weapon = character.Weapon;
                // Y sacarla o guardarla (en la mano o en la espalda).
                bool drawn = character.FirearmDrawn;
                bool known = m_Applied.TryGetValue(id, out var current);
                if (known && current.barra == wanted && current.outfit == outfit.Key
                    && current.weapon == weapon && current.drawn == drawn)
                {
                    continue;
                }

                if (!known) Veil(id, identity.gameObject);

                if (wanted == k_Referee)
                {
                    // Sin un heroe en la escena todavia no hay cabeza para el policia: se reintenta.
                    if (!Referee(identity.gameObject, character.CharacterType == CharacterTypeEnum.ImpBoss, weapon))
                    {
                        if (m_Veiled.TryGetValue(id, out float since) && Time.unscaledTime - since > k_VeilMaxSeconds)
                        {
                            Unveil(id, identity.gameObject);
                        }

                        continue;
                    }
                }
                else Apply(identity.gameObject, barra, number, outfit, stealthy: wanted == -1, weapon: weapon, drawn: drawn);
                m_Applied[id] = (wanted, outfit.Key, weapon, drawn);

                // Vestido: se muestra, y en el mismo frame pasa por el acabado toon.
                Unveil(id, identity.gameObject);
                ClientToonOutline.DressNow(identity.gameObject, character.IsStealthy || character.IsExtracted);
            }

            m_Gone.Clear();
            foreach (var id in m_Applied.Keys)
            {
                if (!m_Seen.Contains(id)) m_Gone.Add(id);
            }

            foreach (var id in m_Gone)
            {
                m_Applied.Remove(id);
            }

            m_Gone.Clear();
            foreach (var id in m_Veiled.Keys)
            {
                if (!m_Seen.Contains(id)) m_Gone.Add(id);
            }

            foreach (var id in m_Gone)
            {
                m_Veiled.Remove(id);
            }
        }

        /// <summary>
        /// Sin el estado de la partida todavia no se sabe de que barra es cada uno: los personajes
        /// que ya llegaron esperan ocultos (con el mismo tope) en vez de verse de fabrica.
        /// </summary>
        void VeilUndressed()
        {
            foreach (var character in ClientCharacters.All)
            {
                if (character == null) continue;
                var identity = character.netIdentity;
                uint id = identity.netId;
                if (!m_Veiled.TryGetValue(id, out float since)) Veil(id, identity.gameObject);
                else if (since >= 0f && Time.unscaledTime - since > k_VeilMaxSeconds) Unveil(id, identity.gameObject);
            }
        }

        void Veil(uint id, GameObject character)
        {
            if (m_Veiled.ContainsKey(id)) return;
            m_Veiled[id] = Time.unscaledTime;
            SetVeil(character, true);
        }

        /// <summary>Lo muestra. Queda anotado (con -1) para no volver a ocultarlo.</summary>
        void Unveil(uint id, GameObject character)
        {
            if (m_Veiled.TryGetValue(id, out float since) && since < 0f) return;
            m_Veiled[id] = -1f;
            SetVeil(character, false);
        }

        void SetVeil(GameObject character, bool hidden)
        {
            character.GetComponentsInChildren(true, m_VeilRenderers);
            foreach (var r in m_VeilRenderers)
            {
                if (r != null) r.forceRenderingOff = hidden;
            }
        }

        void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }
    }
}
