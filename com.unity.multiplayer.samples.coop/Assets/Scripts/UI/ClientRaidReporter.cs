using System;
using System.Threading.Tasks;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using VersusD.Gameplay.UserInput;
using VersusD.MasterServer;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// En una partida por relay, le trae al master lo que en un servidor dedicado haria el
    /// servidor: la ropa puesta, el equipo y el arma con los que se entra, y como termino la
    /// incursion. Cada jugador lo hace solo por si mismo, con su propia sesion.
    /// </summary>
    /// <remarks>
    /// <para>Por relay no hay arbitro: el host es un jugador mas. Por eso no reporta por los otros
    /// (podria vaciarles el bolso o regalarse plata a si mismo); cada uno reporta lo suyo y el master
    /// le aplica topes (<c>progression.P2P_*</c>). En un servidor dedicado esto no hace nada: lo
    /// hace el servidor (ver <see cref="NetworkGameState.IsDedicatedServer"/>).</para>
    ///
    /// <para>El resultado se manda cuando termina la partida, o al irse de la arena si para entonces
    /// ya habia salido o caido. Irse en el medio sin terminar deja la incursion abierta, y el master
    /// la cierra como caida en la proxima: lo que se llevaba se pierde, igual que al caer.</para>
    /// </remarks>
    public class ClientRaidReporter : MonoBehaviour
    {
        const string k_Arena = "BossRoom";

        static ClientRaidReporter s_Instance;

        NetworkGameState m_GameState;
        uint m_DressedNetId;

        // Si el frame anterior estaba en la arena: asi se nota la salida sin depender del evento de
        // cambio de escena, que con carga Single trae la escena vieja vacia (sin nombre).
        bool m_WasInArena;

        // Mi fila del marcador, la ultima que se vio. Al salir de la arena el NetworkGameState ya
        // no existe: lo que se reporta sale de aca.
        ScoreEntry m_Mine;
        bool m_HasMine;

        // La incursion en curso de este jugador.
        string m_RaidId;
        bool m_Starting;
        bool m_Reported;
        int m_LastCarried;
        uint m_GearNetId;
        LoadoutItems m_PendingItems;
        Weapon m_PendingWeapon;
        bool m_GearPending;

        public static void Install()
        {
            if (s_Instance != null) return;
            var go = new GameObject(nameof(ClientRaidReporter));
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<ClientRaidReporter>();
        }

        static MasterServerFacade Facade => FindAnyObjectByType<ConnectionManager>()?.MasterServerFacade;

        void Update()
        {
            bool inArena = SceneManager.GetActiveScene().name == k_Arena && NetworkClient.active;
            if (!inArena)
            {
                if (m_WasInArena) LeaveArena();
                m_WasInArena = false;
                return;
            }

            m_WasInArena = true;

            if (m_GameState == null)
            {
                m_GameState = FindAnyObjectByType<NetworkGameState>();
                if (m_GameState == null) return;
            }

            // Servidor dedicado: la ropa, el equipo y el resultado los maneja el servidor.
            if (m_GameState.IsDedicatedServer) return;

            var character = ClientInputSender.LocalInstance != null ? ClientInputSender.LocalInstance.Character : null;
            if (character == null) return;

            ClaimOutfit(character);

            var facade = Facade;
            if (!m_GameState.IsExtraction || facade == null || !facade.IsAuthenticated || facade.IsGuest) return;

            if (TryGetMyEntry(out var seen))
            {
                m_Mine = seen;
                m_HasMine = true;
            }

            if (m_RaidId == null && !m_Starting) _ = StartRaid(facade);
            ClaimGear(character);
            Track(facade);
        }

        // ── Ropa (todos los modos) ────────────────────────────────────────────────────────────

        void ClaimOutfit(ServerCharacter character)
        {
            if (m_DressedNetId == character.netId) return;
            m_DressedNetId = character.netId;
            var outfit = LocalWardrobe.Current;
            if (outfit.IsEmpty) return;
            character.CmdClaimOutfit(outfit.Cabeza, outfit.Torso, outfit.Piernas, outfit.Calzado);
        }

        // ── Incursion (solo extraccion) ───────────────────────────────────────────────────────

        async Task StartRaid(MasterServerFacade facade)
        {
            m_Starting = true;
            string raidId = Guid.NewGuid().ToString("N");
            var loadout = await facade.MyRaidStartAsync(raidId);
            m_Starting = false;
            if (this == null) return;

            if (loadout == null)
            {
                // Sin incursion que cuente (p. ej. otra arrancada hace menos de un minuto): se juega
                // igual, sin equipo del bolso, y no se reporta nada.
                Debug.LogWarning($"[Extraccion] Esta incursión no va a contar: {facade.LastProfileError}");
                m_RaidId = string.Empty;
                return;
            }

            m_RaidId = raidId;
            m_Reported = false;
            m_LastCarried = 0;
            m_PendingItems = LoadoutRules.FromIds(loadout.items);
            m_PendingWeapon = WeaponRules.FromId(loadout.weapon);
            m_GearPending = m_PendingItems != LoadoutItems.None || m_PendingWeapon != Weapon.None;
            m_GearNetId = 0;
        }

        void ClaimGear(ServerCharacter character)
        {
            if (!m_GearPending || m_GearNetId == character.netId) return;
            m_GearNetId = character.netId;
            m_GearPending = false;
            character.CmdClaimGear(m_PendingItems, m_PendingWeapon);
        }

        void Track(MasterServerFacade facade)
        {
            if (string.IsNullOrEmpty(m_RaidId) || m_Reported || !m_HasMine) return;

            if (m_Mine.Status == RaidStatus.InRaid) m_LastCarried = m_Mine.Carried;
            if (m_GameState.Phase == MatchPhase.Ended) Report(facade, m_Mine, WonRaid(m_Mine));
        }

        /// <summary>Al irse de la arena: si ya habia salido o caido, eso cuenta aunque no haya terminado la partida.</summary>
        void LeaveArena()
        {
            var facade = Facade;
            if (!m_Reported && !string.IsNullOrEmpty(m_RaidId) && facade != null && m_HasMine
                && m_Mine.Status != RaidStatus.InRaid)
            {
                Report(facade, m_Mine, false);
            }
            else if (!m_Reported && !string.IsNullOrEmpty(m_RaidId))
            {
                Debug.Log("[Extraccion] Saliste sin salir ni caer: la incursión queda abierta y el master la cierra como caída.");
            }

            m_RaidId = null;
            m_Starting = false;
            m_GearPending = false;
            m_HasMine = false;
            m_GameState = null;
            m_DressedNetId = 0;
        }

        void Report(MasterServerFacade facade, ScoreEntry mine, bool won)
        {
            m_Reported = true;
            bool extracted = mine.Status == RaidStatus.Extracted;
            Debug.Log($"[Extraccion] Reportando la incursión: {(extracted ? "salió" : "cayó")}, ${(extracted ? mine.Score : m_LastCarried)}, {mine.PlayerKills} bajas.");
            _ = ReportAsync(facade, new MyRaidResultRequest
            {
                raid_id = m_RaidId,
                extracted = extracted,
                // Lo mismo que reporta el servidor dedicado: lo sacado, o lo que llevaba al caer
                // (el seguro le devuelve la mitad, del lado del master).
                cash = extracted ? mine.Score : m_LastCarried,
                kills = mine.PlayerKills,
                won = won,
            });
        }

        static async Task ReportAsync(MasterServerFacade facade, MyRaidResultRequest request)
        {
            var profile = await facade.MyRaidResultAsync(request);
            if (profile == null) Debug.LogWarning($"[Extraccion] El master no tomó la incursión: {facade.LastProfileError}");
            else Debug.Log($"[Extraccion] Incursión guardada. Guita: ${profile.guita}.");
        }

        /// <summary>
        /// Mi fila del marcador. Se busca con el id que este cliente mando al conectarse
        /// (<see cref="ClientAuthPayload"/>), que es con el que el servidor arma el marcador. Por
        /// relay NO es el PlayerId del master: es el GUID local del cliente. Buscar con el del
        /// master no encontraba nunca la fila, y por eso no se reportaba nada.
        /// </summary>
        bool TryGetMyEntry(out ScoreEntry mine)
        {
            mine = default;
            string playerId = ClientAuthPayload.Current?.PlayerId;
            if (m_GameState == null || string.IsNullOrEmpty(playerId)) return false;
            foreach (var entry in m_GameState.Scores)
            {
                if (entry.PlayerId != playerId) continue;
                mine = entry;
                return true;
            }

            return false;
        }

        /// <summary>El Rey del Puerto: el que mas saco entre los jugadores, como en el servidor dedicado.</summary>
        bool WonRaid(ScoreEntry mine)
        {
            if (mine.Status != RaidStatus.Extracted || mine.Score <= 0) return false;
            foreach (var entry in m_GameState.Scores)
            {
                if (entry.IsBot || entry.Status != RaidStatus.Extracted || entry.PlayerId == mine.PlayerId) continue;
                if (entry.Score > mine.Score) return false;
            }

            return true;
        }
    }
}
