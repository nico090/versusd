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
    // Tinte por barra, paleta y referis.
    public partial class ClientBarraTint
    {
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
    }
}
