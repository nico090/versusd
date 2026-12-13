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
    // Modelos de la eleccion de personaje y a que barra pertenece cada uno.
    public partial class ClientBarraTint
    {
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
    }
}
