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
    // Ropa y armas armadas con primitivas: camiseta, medias, botines, numero, bufanda, fierros.
    public partial class ClientBarraTint
    {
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
    }
}
