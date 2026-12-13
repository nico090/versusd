using System;
using System.Collections;
using Mirror;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Actions;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character.AI;
using Unity.Multiplayer.Samples.BossRoom;
using UnityEngine;
using UnityEngine.Serialization;
using Action = VersusD.Gameplay.Actions.Action;

namespace VersusD.Gameplay.GameplayObjects.Character
{
    // Equipo, ropa y armas: lo que lleva encima y lo que reclama un cliente por relay.
    public partial class ServerCharacter
    {
        public LoadoutItems Loadout => m_Loadout;

        /// <summary>Server-only: pone el equipo y, si estaba con la vida llena, la sube al nuevo tope.</summary>
        [Server]
        public void SetLoadout(LoadoutItems items)
        {
            bool wasFull = HitPoints >= MaxHitPoints;
            m_Loadout = items;
            if (wasFull) HitPoints = MaxHitPoints;
        }

        /// <summary>Lo que aporta la ropa puesta. Neutro fuera de la extraccion y en los monstruos.</summary>
        public WardrobeBonus WardrobeBonus => IsNpc ? WardrobeBonus.None : WardrobeRules.BonusFor(Outfit, m_OutfitCounts);

        /// <summary>
        /// Server-only: viste al personaje. Las mejoras cuentan solo si el modo de la partida es
        /// extraccion; la prenda se ve igual en cualquiera. Si estaba con la vida llena, la sube
        /// al nuevo tope, como <see cref="SetLoadout"/>.
        /// </summary>
        [Server]
        public void SetOutfit(Outfit outfit, GameMode mode)
        {
            bool wasFull = HitPoints >= MaxHitPoints;
            m_OutfitCabeza = outfit.Cabeza;
            m_OutfitTorso = outfit.Torso;
            m_OutfitPiernas = outfit.Piernas;
            m_OutfitCalzado = outfit.Calzado;
            m_OutfitCounts = WardrobeRules.Counts(mode);
            if (wasFull) HitPoints = MaxHitPoints;
        }

        /// <summary>
        /// Server: uno de cada <see cref="NpcBalance.ShooterEvery"/> policias comunes sale con
        /// revolver (el comisario no). Por netId, asi no depende del azar del orden de aparicion.
        /// </summary>
        [Server]
        void ArmPoliceIfShooter()
        {
            if (!IsNpc || CharacterType == CharacterTypeEnum.ImpBoss) return;
            if (netId % NpcBalance.ShooterEvery != 0) return;
            m_Weapon = Weapon.Revolver;
            m_Ammo = 0;
            m_FirearmDrawn = true;
        }

        /// <summary>El jugador saca o guarda el arma (cambiar de mano, tipo Fortnite).</summary>
        [Command]
        public void CmdSetFirearmDrawn(bool drawn)
        {
            ServerSetFirearmDrawn(drawn);
        }

        /// <summary>Server: saca o guarda el arma. Los bots la llevan siempre en la mano.</summary>
        [Server]
        public void ServerSetFirearmDrawn(bool drawn)
        {
            m_FirearmDrawn = drawn && m_Weapon != Weapon.None;
        }

        /// <summary>El arma que lleva encima. <see cref="Weapon.None"/> fuera de la extraccion.</summary>
        public Weapon Weapon => m_Weapon;

        /// <summary>Balas que le quedan.</summary>
        public int Ammo => m_Ammo;

        /// <summary>
        /// Server-only: le da el arma con la municion llena. En un modo que no es extraccion no le da
        /// nada, aunque el master la haya mandado: el que decide es el servidor dedicado.
        /// </summary>
        [Server]
        public void SetWeapon(Weapon weapon, GameMode mode)
        {
            if (IsNpc || !WeaponRules.Allowed(mode) || Array.IndexOf(WeaponRules.All, weapon) < 0) weapon = Weapon.None;
            m_Weapon = weapon;
            m_Ammo = (byte)WeaponRules.Ammo(weapon);
            if (weapon == Weapon.None) m_FirearmDrawn = false;
        }

        // ── Partidas por relay: lo que el jugador trae del master ─────────────────────────────

        // En un servidor dedicado la ropa y el equipo los pide el servidor al master (ServerWardrobe,
        // ServerExtractionDirector). En una partida por relay no hay quien los pida con autoridad: el
        // cliente los trae con su sesion y los reclama aca. El master ya los saco del bolso; lo que
        // se le cree al cliente esta acotado (ropa valida, una sola vez el equipo, solo extraccion).

        bool m_GearClaimed;

        static bool TrustsClientClaims => VersusD.DedicatedServer.DedicatedServerBootstrapper.Current == null;

        /// <summary>Partida por relay: el jugador se pone la ropa que tiene puesta en el master.</summary>
        [Command]
        public void CmdClaimOutfit(Garment cabeza, Garment torso, Garment piernas, Garment calzado)
        {
            if (!TrustsClientClaims || IsNpc) return;
            var outfit = WardrobeRules.Sanitize(new Outfit
            {
                Cabeza = cabeza, Torso = torso, Piernas = piernas, Calzado = calzado,
            });
            SetOutfit(outfit, MatchSettings.Mode);
        }

        /// <summary>
        /// Partida por relay, extraccion: el equipo y el arma con los que entra, que el master ya
        /// saco de su bolso (raid-start propio). Una sola vez por personaje.
        /// </summary>
        [Command]
        public void CmdClaimGear(LoadoutItems items, Weapon weapon)
        {
            if (!TrustsClientClaims || IsNpc || m_GearClaimed) return;
            if (MatchSettings.Mode != GameMode.Extraction) return;
            m_GearClaimed = true;
            SetLoadout(items & (LoadoutItems.Botiquin | LoadoutItems.Zapatillas | LoadoutItems.Manopla | LoadoutItems.Seguro));
            SetWeapon(weapon, MatchSettings.Mode);
        }

        /// <summary>
        /// Server-only: gasta una bala de <paramref name="weapon"/> si es la que lleva, le quedan
        /// balas y el modo es extraccion. False si no se puede disparar: la accion no sale.
        /// </summary>
        [Server]
        public bool TryConsumeAmmo(Weapon weapon)
        {
            if (weapon == Weapon.None || m_Weapon != weapon) return false;
            // Los policias armados no se quedan sin balas, y tiran en cualquier modo.
            if (IsNpc) return true;
            if (m_Ammo == 0) return false;
            if (!WeaponRules.Allowed(MatchSettings.Mode)) return false;
            m_Ammo--;
            return true;
        }
    }
}
