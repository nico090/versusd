using System;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using Unity.Multiplayer.Samples.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI
{
    public class ClientBossRoomLoadingScreen : ClientLoadingScreen
    {
        [SerializeField]
        PersistentPlayerRuntimeCollection m_PersistentPlayerRuntimeCollection;

        Text[] m_Texts;

        /// <summary>
        /// La base escribe el nombre interno de la escena ("BossRoom", herencia del sample) y no
        /// deja cambiarlo: el campo es privado y el metodo no es virtual, y el paquete se compila
        /// aparte. Se reemplaza aca, despues de que lo escribe, por como lo diria el barrio
        /// (<see cref="Relato.Escena"/>). Son tres o cuatro textos: recorrerlos no cuesta nada.
        /// </summary>
        void LateUpdate()
        {
            m_Texts ??= GetComponentsInChildren<Text>(true);
            foreach (var text in m_Texts)
            {
                if (text == null) continue;
                string shown = Relato.Escena(text.text);
                if (!ReferenceEquals(shown, text.text)) text.text = shown;
            }
        }

        protected override void AddOtherPlayerProgressBar(ulong clientId, NetworkedLoadingProgressTracker progressTracker)
        {
            base.AddOtherPlayerProgressBar(clientId, progressTracker);
            m_LoadingProgressBars[clientId].NameText.text = GetPlayerName(clientId);
        }

        protected override void UpdateOtherPlayerProgressBar(ulong clientId, int progressBarIndex)
        {
            base.UpdateOtherPlayerProgressBar(clientId, progressBarIndex);
            m_LoadingProgressBars[clientId].NameText.text = GetPlayerName(clientId);
        }

        string GetPlayerName(ulong clientId)
        {
            foreach (var player in m_PersistentPlayerRuntimeCollection.Items)
            {
                if (clientId == player.OwnerClientId)
                {
                    return player.NetworkNameState.Name;
                }
            }
            return "";
        }
    }
}
