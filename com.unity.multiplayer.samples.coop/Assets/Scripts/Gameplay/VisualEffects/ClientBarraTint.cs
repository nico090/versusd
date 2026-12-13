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
    public class ClientBarraTint : MonoBehaviour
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

            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent(out ServerCharacter character))
                {
                    continue;
                }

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
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent(out ServerCharacter _)) continue;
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

        // ── Modelos de vista previa ───────────────────────────────────────────────────────────

        /// <summary>La misma clave que usa el selector de equipo (ClubSelectorUI).</summary>
        const string k_PreferredClubKey = "VersusD.PreferredClub";

        /// <summary>Que equipo y que ropa tiene puesta cada modelo de vista previa, por instancia.</summary>
        readonly Dictionary<int, (int club, int outfit)> m_Previews = new Dictionary<int, (int, int)>();

        /// <summary>
        /// Los personajes que se ven en la eleccion (y en cualquier pantalla que no sea la arena)
        /// no son objetos de red, asi que el recorrido de <see cref="NetworkClient.spawned"/> no
        /// los ve. Se visten igual, con el equipo que eligio este jugador y la 10.
        /// </summary>
        void DressPreviews()
        {
            int stored = PlayerPrefs.GetInt(k_PreferredClubKey, 0);
            int club = ClubColors.IsValid(stored) ? stored : 0;
            // La ropa que este jugador tiene puesta: el Vestuario la muestra en cualquier modo.
            var outfit = LocalWardrobe.Current;

            foreach (var animator in FindObjectsByType<Animator>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (animator == null || animator.GetComponentInParent<NetworkIdentity>() != null) continue;
                if (FindBone(animator.transform, "Bone_Hips") == null) continue;

                int id = animator.gameObject.GetInstanceID();
                if (m_Previews.TryGetValue(id, out var dressed) && dressed.club == club && dressed.outfit == outfit.Key) continue;

                Apply(animator.gameObject, club, 10, outfit);
                m_Previews[id] = (club, outfit.Key);
                // La vista previa tambien con el sombreado y el contorno de la arena.
                ClientToonOutline.DressNow(animator.gameObject);
            }
        }

        /// <summary>Indice en <see cref="ClubColors.All"/>, o -1 si todavia no se sabe.</summary>
        int BarraIndexFor(NetworkIdentity identity, out int shirtNumber)
        {
            shirtNumber = 0;
            var nameState = identity.GetComponentInChildren<NetworkNameState>();
            string name = nameState != null ? nameState.Name : null;
            if (string.IsNullOrEmpty(name))
            {
                return -1;
            }

            foreach (var entry in m_GameState.Scores)
            {
                if (entry.PlayerName == name)
                {
                    // Numeros de camiseta clasicos: del 1 al 11, y despues se repiten.
                    shirtNumber = Mathf.Abs(entry.PlayerNumber) % 11 + 1;
                    // El equipo que eligio en la sala, no el de su numero.
                    return ClubColors.IsValid(entry.Club) ? entry.Club : ClubColors.DefaultFor(entry.PlayerNumber);
                }
            }

            return -1;
        }

        void Apply(GameObject character, int barraIndex, int shirtNumber, Outfit outfit, bool stealthy = false,
            Weapon weapon = Weapon.None, bool drawn = false)
        {
            // La silueta y el pelo del puesto antes que nada: la bufanda y el numero se ajustan
            // a la escala que quede.
            // El gorro va en los colores del club; sin club (todavia no se sabe), crema y tinta.
            var club = ClubColors.IsValid(barraIndex) ? ClubColors.At(barraIndex) : default;
            ClientCharacterLook.Apply(character,
                ClubColors.IsValid(barraIndex) ? club.Primary : new Color(0.957f, 0.914f, 0.824f),
                ClubColors.IsValid(barraIndex) ? club.Secondary : new Color(0.10f, 0.11f, 0.16f),
                outfit.Cabeza);

            // Bufanda y equipo primero, y afuera del recorrido de renderers: no se tinen solos.
            Scarf(character, barraIndex);
            Kit(character, barraIndex, shirtNumber, outfit, weapon, drawn);

            var renderers = character.GetComponentsInChildren<Renderer>(true);

            // Con sigilo el pelo tambien desaparece: el modelo se vuelve translucido y un gorro
            // flotando lo delataria.
            foreach (var t in character.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == ClientCharacterLook.HairName) t.gameObject.SetActive(!stealthy);
            }

            if (barraIndex < 0 && stealthy)
            {
                // Sigilo: sin bloque, para que el material translucido del sigilo se vea tal cual.
                foreach (var r in renderers)
                {
                    if (r is ParticleSystemRenderer || IsOutfit(r.transform)) continue;
                    r.SetPropertyBlock(null);
                }

                return;
            }

            var skin = ClientCharacterLook.SkinFor(character);
            int puesto = ClientCharacterLook.PuestoIndex(character);
            if (barraIndex < 0)
            {
                // Sin barra todavia: camiseta crema lisa, short gris.
                var neutral = Palette(new Color(0.90f, 0.87f, 0.80f), new Color(0.90f, 0.87f, 0.80f), skin, new Color(0.35f, 0.36f, 0.40f), outfit);
                Dress(renderers, neutral, "neutral|" + puesto + "|" + outfit.Key, skin, k_PlayerRim, neutral[0]);
                return;
            }

            var barra = ClubColors.All[barraIndex];
            // El primario en la camiseta, el secundario en mangas y medias; el borde, crema para todos.
            var kit = Palette(barra.Primary, barra.Secondary, skin, k_Shorts, outfit);
            Dress(renderers, kit, "barra" + barraIndex + "|" + puesto + "|" + outfit.Key, skin, k_PlayerRim, barra.Primary);
        }

        /// <summary>Pantalon oscuro para todos (docs/ARTE.md): la camiseta es lo que distingue.</summary>
        static readonly Color k_Shorts = new Color(0.14f, 0.145f, 0.18f);

        static readonly Color k_HairColor = new Color(0.16f, 0.11f, 0.08f);

        /// <summary>
        /// Un color por <see cref="KitZone"/>, en su orden. La ropa comprada cambia que zona va de
        /// que color, pero siempre con los colores del club: en futbol y por equipos los dos lados
        /// se tienen que seguir distinguiendo (docs/plans/TIENDA-EXTRACCION.md).
        /// </summary>
        static Color[] Palette(Color shirt, Color sleeves, Color skin, Color shorts, Outfit outfit = default)
        {
            var palette = new[]
            {
                shirt,                               // Camiseta
                sleeves,                             // Manga
                shorts,                              // Short
                sleeves,                             // Media
                new Color(0.05f, 0.05f, 0.06f),      // Botin
                skin,                                // Piel
                k_HairColor,                         // Pelo
                shirt * 0.75f,                       // Faldon
                skin,                                // Rodilla
            };

            switch (outfit.Torso)
            {
                case Garment.BuzoCanguro:
                    // Buzo: manga larga del mismo color, un poco mas apagado que la camiseta.
                    palette[(int)KitZone.Camiseta] = shirt * 0.88f;
                    palette[(int)KitZone.Manga] = shirt * 0.88f;
                    palette[(int)KitZone.Faldon] = shirt * 0.7f;
                    break;
                case Garment.CamperaRompeviento:
                    // Rompeviento: los colores del club al reves, cuerpo del secundario.
                    palette[(int)KitZone.Camiseta] = sleeves;
                    palette[(int)KitZone.Manga] = shirt;
                    palette[(int)KitZone.Faldon] = sleeves * 0.75f;
                    break;
            }

            switch (outfit.Piernas)
            {
                case Garment.Jogging:
                    // Pantalon largo: tapa la rodilla y las medias.
                    palette[(int)KitZone.Rodilla] = shorts;
                    palette[(int)KitZone.Media] = shorts;
                    break;
                case Garment.Bermuda:
                    palette[(int)KitZone.Short] = sleeves;
                    break;
            }

            switch (outfit.Calzado)
            {
                case Garment.Botines:
                    palette[(int)KitZone.Botin] = shirt;
                    break;
                case Garment.Ojotas:
                    // En ojotas no hay medias; con jogging el pantalon igual las tapa.
                    if (outfit.Piernas != Garment.Jogging) palette[(int)KitZone.Media] = skin;
                    palette[(int)KitZone.Botin] = skin;
                    break;
            }

            return palette;
        }

        /// <summary>
        /// Viste el cuerpo por pieza: el torso con la textura de la ropa (ver
        /// <see cref="ClientKitTexture"/>), cara, orejas y manos con la piel lisa, el pelo
        /// oscuro, y ojos y boca como vienen. Todo con bloque de propiedades: el material queda
        /// igual.
        /// </summary>
        void Dress(Renderer[] renderers, Color[] palette, string key, Color skin, Color rim, Color fallbackShirt)
        {
            foreach (var r in renderers)
            {
                if (r is ParticleSystemRenderer) continue;
                if (IsOutfit(r.transform)) continue;

                var material = r.sharedMaterial;
                if (material == null) continue;

                string n = r.name;
                Texture texture = null;
                Color color;

                if (n.Contains("Torso") && r is SkinnedMeshRenderer body)
                {
                    var kit = ClientKitTexture.For(body, palette, key);
                    // Sin malla legible: camiseta lisa en todo el cuerpo, mejor que el circuito.
                    texture = kit != null ? kit : Texture2D.whiteTexture;
                    color = kit != null ? Color.white : fallbackShirt;
                }
                else if (n.Contains("Glove") || n.Contains("Hand") || n.Contains("Ears")
                         || (n.Contains("_Head") && r is SkinnedMeshRenderer))
                {
                    texture = Texture2D.whiteTexture;
                    color = skin;
                }
                else if (n.Contains("_Hair"))
                {
                    texture = Texture2D.whiteTexture;
                    color = k_HairColor;
                }
                else
                {
                    // Ojos, boca, cabezas nuevas y lo que quede: su color de fabrica, sin tinte.
                    color = Color.white;
                }

                r.GetPropertyBlock(m_Block);
                if (texture != null)
                {
                    if (material.HasProperty(k_MainTex)) m_Block.SetTexture(k_MainTex, texture);
                    if (material.HasProperty(k_BaseMap)) m_Block.SetTexture(k_BaseMap, texture);
                }

                if (material.HasProperty(k_Color)) m_Block.SetColor(k_Color, texture != null ? color : material.GetColor(k_Color) * color);
                else if (material.HasProperty(k_BaseColor)) m_Block.SetColor(k_BaseColor, texture != null ? color : material.GetColor(k_BaseColor) * color);
                if (material.HasProperty(k_RimColor)) m_Block.SetColor(k_RimColor, rim);
                r.SetPropertyBlock(m_Block);
            }
        }

        /// <summary>
        /// El enemigo como referi: todo negro con el borde amarillo, sin casco ni arma, con la
        /// tarjeta en la mano (roja la del jefe).
        /// </summary>
        bool Referee(GameObject character, bool boss, Weapon weapon = Weapon.None)
        {
            foreach (var t in character.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == k_KitName) Destroy(t.gameObject);
            }

            ClientFootballProps.Dress(character, null, boss);
            var skin = ClientCharacterLook.SkinFor(character);
            var kit = Palette(k_RefereeBody, k_RefereeBody, skin, k_PolicePants);
            Dress(character.GetComponentsInChildren<Renderer>(true), kit, "policia", skin,
                boss ? k_ComisarioRim : k_RefereeRim, k_RefereeBody);
            // El policia armado: revolver en la mano en vez de la tonfa.
            var hand = FindBone(character.transform, "Bone_RightHand");
            if (weapon != Weapon.None && hand != null)
            {
                foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                {
                    if (t != hand && t.name == k_KitName) t.gameObject.SetActive(false);
                }

                Gun(hand, weapon);
            }

            return ClientPoliceHead.Apply(character, k_RefereeBody, k_CapVisor);
        }

        // ── Equipo de futbol ──────────────────────────────────────────────────────────────────

        const string k_KitName = "Equipo";

        /// <summary>True si es parte de la bufanda o del equipo que agrega este componente.</summary>
        static bool IsOutfit(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                if (t.name == k_ScarfName || t.name == k_KitName || t.name == ClientCharacterLook.HairName) return true;
                if (t.GetComponent<NetworkIdentity>() != null) return false;
            }

            return false;
        }

        /// <summary>
        /// Medias de la barra, botines negros y el numero en la espalda. Cada pieza cuelga del
        /// hueso que la mueve, asi acompana la animacion sin codigo por frame.
        /// </summary>
        /// <remarks>
        /// Las medias se arman en el espacio del hueso de la pierna: el pie es su hijo, asi que la
        /// distancia rodilla-pie en ese espacio es fija y la media siempre la cubre, sea cual sea
        /// la escala que le dejaron los pases de proporciones.
        /// </remarks>
        static void Kit(GameObject character, int barraIndex, int shirtNumber, Outfit outfit, Weapon weapon = Weapon.None,
            bool drawn = false)
        {
            // Se borra el anterior: barato, y cambia poco (un respawn, un cambio de barra).
            foreach (var t in character.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == k_KitName) Destroy(t.gameObject);
            }

            if (barraIndex < 0) return;

            var barra = ClubColors.All[barraIndex];

            // Nada de fantasia: afuera alas, cascos y armas, adentro pelota, banderin, bengala o
            // bombo segun la clase.
            ClientFootballProps.Dress(character, barra, false);

            // Las medias siguen al pantalon: con jogging son del color del pantalon, con ojotas
            // (y sin jogging) no hay.
            bool jogging = outfit.Piernas == Garment.Jogging;
            bool ojotas = outfit.Calzado == Garment.Ojotas;
            var sock = jogging ? ClientZoneVisuals.BuildMaterial(k_Shorts)
                : ojotas ? null
                : ClientZoneVisuals.BuildMaterial(barra.Secondary);
            var boot = ClientZoneVisuals.BuildMaterial(outfit.Calzado == Garment.Botines || ojotas
                ? barra.Primary
                : new Color(0.06f, 0.06f, 0.07f));

            foreach (var side in new[] { "Left", "Right" })
            {
                var leg = FindBone(character.transform, $"Bone_{side}Leg");
                var foot = FindBone(character.transform, $"Bone_{side}Foot");
                if (leg != null && foot != null && sock != null) Sock(leg, foot, sock);
                if (foot != null) Boot(foot, boot, ojotas);
            }

            var spine = FindBone(character.transform, "Bone_Spine");
            if (spine != null)
            {
                Number(spine, character.transform, shirtNumber, barra);
                Torso(spine, character.transform, outfit.Torso, barra);
            }

            var hand = FindBone(character.transform, "Bone_RightHand");
            if (weapon == Weapon.None) return;
            if (drawn && hand != null)
            {
                // En la mano: lo que la clase tenia en la derecha (palo, piedra, cuchillo...) se
                // guarda, si no el arma quedaba adentro del bombo o tapada por el puño.
                foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                {
                    if (t != hand && t.name == k_KitName) t.gameObject.SetActive(false);
                }

                Gun(hand, weapon);
            }
            else if (spine != null)
            {
                Holster(spine, character.transform, weapon);
            }
        }

        /// <summary>Las armas se ven mas grandes que en la vida real: los cuerpos son cabezones y de puño grueso.</summary>
        const float k_GunScale = 1.25f;

        /// <summary>
        /// El arma en la mano derecha (ver <see cref="ClientWeaponModels"/>). Medida en el mundo,
        /// como las botas, sea cual sea la escala del hueso, y alineada con el personaje: el caño
        /// para adelante.
        /// </summary>
        static void Gun(Transform hand, Weapon weapon)
        {
            var root = KitRoot(hand);
            var lossy = hand.lossyScale;
            root.localScale = new Vector3(k_GunScale / Mathf.Max(0.01f, lossy.x), k_GunScale / Mathf.Max(0.01f, lossy.y),
                k_GunScale / Mathf.Max(0.01f, lossy.z));
            // Cuelga de la mano para seguirla, pero la acomoda cada frame ClientWeaponModels.Held:
            // la culata delante del puño y el caño siempre para adelante, gire como gire la muñeca.
            root.gameObject.AddComponent<ClientWeaponModels.Held>();

            // El material del cuerpo, para que el arma tenga la misma luz toon.
            var body = hand.root.GetComponentInChildren<SkinnedMeshRenderer>();
            ClientWeaponModels.Build(root, weapon, body != null ? body.sharedMaterial : null);
        }

        /// <summary>El arma guardada: colgada en diagonal en la espalda, como un fusil al hombro.</summary>
        static void Holster(Transform spine, Transform character, Weapon weapon)
        {
            var root = KitRoot(spine);
            var lossy = spine.lossyScale;
            root.localScale = new Vector3(k_GunScale / Mathf.Max(0.01f, lossy.x), k_GunScale / Mathf.Max(0.01f, lossy.y),
                k_GunScale / Mathf.Max(0.01f, lossy.z));
            root.position = spine.position + character.rotation * new Vector3(0f, 0.12f, -0.3f);
            // Caño para arriba y cruzado.
            root.rotation = character.rotation * Quaternion.Euler(-75f, 0f, 35f);

            var body = character.GetComponentInChildren<SkinnedMeshRenderer>();
            ClientWeaponModels.Build(root, weapon, body != null ? body.sharedMaterial : null);
        }

        /// <summary>
        /// Lo que la textura sola no alcanza a mostrar de un buzo o una campera: la capucha y el
        /// bolsillo canguro, o el cierre. Cuelga de la columna, como el numero.
        /// </summary>
        static void Torso(Transform spine, Transform character, Garment garment, Barra barra)
        {
            if (garment != Garment.BuzoCanguro && garment != Garment.CamperaRompeviento) return;

            var root = KitRoot(spine);
            var lossy = spine.lossyScale;
            root.localScale = new Vector3(1f / Mathf.Max(0.01f, lossy.x), 1f / Mathf.Max(0.01f, lossy.y),
                1f / Mathf.Max(0.01f, lossy.z));
            root.position = spine.position;
            root.rotation = character.rotation;

            if (garment == Garment.BuzoCanguro)
            {
                var hood = ScarfPiece(PrimitiveType.Sphere, root, ClientZoneVisuals.BuildMaterial(barra.Primary * 0.8f));
                hood.localPosition = new Vector3(0f, 0.40f, -0.20f);
                hood.localScale = new Vector3(0.34f, 0.16f, 0.16f);

                var pocket = ScarfPiece(PrimitiveType.Cube, root, ClientZoneVisuals.BuildMaterial(barra.Secondary));
                pocket.localPosition = new Vector3(0f, -0.02f, 0.21f);
                pocket.localScale = new Vector3(0.26f, 0.11f, 0.03f);
            }
            else
            {
                var zip = ScarfPiece(PrimitiveType.Cube, root, ClientZoneVisuals.BuildMaterial(k_PlayerRim));
                zip.localPosition = new Vector3(0f, 0.12f, 0.21f);
                zip.localScale = new Vector3(0.025f, 0.36f, 0.02f);
            }
        }

        static Transform KitRoot(Transform bone)
        {
            var root = new GameObject(k_KitName).transform;
            root.SetParent(bone, false);
            return root;
        }

        static void Sock(Transform leg, Transform foot, Material material)
        {
            var toFoot = leg.InverseTransformPoint(foot.position);
            if (toFoot.sqrMagnitude < 1e-6f) return;

            var root = KitRoot(leg);
            var piece = ScarfPiece(PrimitiveType.Cylinder, root, material);
            // A media altura entre rodilla y tobillo, a lo largo del hueso.
            piece.localPosition = toFoot * 0.55f;
            piece.localRotation = Quaternion.FromToRotation(Vector3.up, toFoot.normalized);
            // Grosor en el mundo fijo (0.17 m), largo del 80% del tramo, en unidades del hueso.
            float worldToLocal = 1f / Mathf.Max(0.01f, leg.lossyScale.x);
            piece.localScale = new Vector3(0.17f * worldToLocal, toFoot.magnitude * 0.4f, 0.17f * worldToLocal);
        }

        static void Boot(Transform foot, Material material, bool ojotas = false)
        {
            var root = KitRoot(foot);
            var piece = ScarfPiece(PrimitiveType.Cube, root, material);
            var lossy = foot.lossyScale;
            root.localScale = new Vector3(1f / Mathf.Max(0.01f, lossy.x), 1f / Mathf.Max(0.01f, lossy.y),
                1f / Mathf.Max(0.01f, lossy.z));
            // Alineado con el personaje y apoyado en el piso, no con el hueso del pie.
            root.rotation = foot.root.rotation;
            if (ojotas)
            {
                // La suela sola, finita, y el pie al aire (la piel la pone la paleta).
                piece.localPosition = new Vector3(0f, -0.07f, 0.05f);
                piece.localScale = new Vector3(0.14f, 0.025f, 0.27f);
                return;
            }

            piece.localPosition = new Vector3(0f, -0.03f, 0.05f);
            piece.localScale = new Vector3(0.15f, 0.09f, 0.26f);
        }

        static void Number(Transform spine, Transform character, int number, Barra barra)
        {
            var root = KitRoot(spine);
            var lossy = spine.lossyScale;
            root.localScale = new Vector3(1f / Mathf.Max(0.01f, lossy.x), 1f / Mathf.Max(0.01f, lossy.y),
                1f / Mathf.Max(0.01f, lossy.z));
            // En la espalda: detras del torso, mirando para atras.
            root.position = spine.position - character.forward * 0.24f + Vector3.up * 0.18f;
            root.rotation = Quaternion.LookRotation(-character.forward, Vector3.up) * Quaternion.Euler(0f, 180f, 0f);

            var label = new GameObject("Numero");
            label.transform.SetParent(root, false);
            var tmp = label.AddComponent<TextMeshPro>();
            tmp.text = number.ToString();
            tmp.fontSize = 3.2f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.color = barra.Secondary;
            tmp.outlineColor = new Color32(13, 13, 31, 255);
            tmp.outlineWidth = 0.25f;
            tmp.rectTransform.sizeDelta = new Vector2(0.6f, 0.5f);
        }

        // ── Bufanda ───────────────────────────────────────────────────────────────────────────

        const string k_ScarfName = "Bufanda";

        /// <summary>
        /// La bufanda de la barra, colgada del hueso de la cabeza: dos vueltas a rayas y una punta
        /// que cae sobre el pecho. Con sigilo se esconde, igual que el tinte.
        /// </summary>
        /// <remarks>
        /// Las escalas de hueso de los personajes estan ajustadas (ver BodyProportionPass), asi
        /// que el tamano se compensa con la escala acumulada del hueso: la bufanda mide lo mismo
        /// en todos los cuerpos.
        /// </remarks>
        static void Scarf(GameObject character, int barraIndex)
        {
            var head = FindBone(character.transform, "Bone_Head");
            if (head == null) return;

            var existing = head.Find(k_ScarfName);
            if (barraIndex < 0)
            {
                if (existing != null) existing.gameObject.SetActive(false);
                return;
            }

            if (existing != null) Destroy(existing.gameObject);

            var barra = ClubColors.All[barraIndex];
            var root = new GameObject(k_ScarfName).transform;
            root.SetParent(head, false);
            var lossy = head.lossyScale;
            root.localScale = new Vector3(1f / Mathf.Max(0.01f, lossy.x), 1f / Mathf.Max(0.01f, lossy.y),
                1f / Mathf.Max(0.01f, lossy.z));
            root.localPosition = Vector3.zero;
            // Alineada al personaje y no al hueso, que en cada rig apunta para otro lado.
            root.rotation = character.transform.rotation;

            var primary = ClientZoneVisuals.BuildMaterial(barra.Primary);
            var secondary = ClientZoneVisuals.BuildMaterial(barra.Secondary);

            for (int i = 0; i < 2; i++)
            {
                var turn = ScarfPiece(PrimitiveType.Cylinder, root, i == 0 ? primary : secondary);
                turn.localPosition = new Vector3(0f, -0.04f - i * 0.07f, 0f);
                turn.localScale = new Vector3(0.36f, 0.035f, 0.34f);
            }

            for (int i = 0; i < 4; i++)
            {
                var tail = ScarfPiece(PrimitiveType.Cube, root, i % 2 == 0 ? primary : secondary);
                tail.localPosition = new Vector3(0.08f, -0.17f - i * 0.09f, 0.17f);
                tail.localRotation = Quaternion.Euler(8f, 0f, 0f);
                tail.localScale = new Vector3(0.11f, 0.09f, 0.03f);
            }
        }

        static Transform ScarfPiece(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (material != null) renderer.sharedMaterial = material;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static Transform FindBone(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindBone(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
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
