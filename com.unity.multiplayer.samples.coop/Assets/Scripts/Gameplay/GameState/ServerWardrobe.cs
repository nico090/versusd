using System.Threading.Tasks;
using UnityEngine;
using VersusD.DedicatedServer;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Server-only: le pone a cada personaje la ropa que su jugador tiene puesta en el master
    /// server, en cualquier modo (la ropa se ve en todos). Las mejoras las prende o apaga
    /// <see cref="ServerCharacter.SetOutfit"/> segun el modo.
    /// </summary>
    /// <remarks>
    /// <para>Solo en un servidor dedicado: es el unico que tiene el secreto para preguntarle al
    /// master por la ropa de otros. En una partida P2P nadie va vestido con lo comprado.</para>
    ///
    /// <para>Los bots no tienen perfil: en la extraccion van con ropa al azar (decision del
    /// 2026-12-11), en los otros modos con la de fabrica.</para>
    /// </remarks>
    static class ServerWardrobe
    {
        static readonly System.Random s_Random = new System.Random();

        public static void Dress(ServerCharacter character, string playerId, bool isBot, GameMode mode)
        {
            if (character == null) return;

            if (isBot)
            {
                // Ropa y arma al azar, solo en la extraccion (decision del 2026-12-11).
                if (mode == GameMode.Extraction)
                {
                    character.SetOutfit(WardrobeRules.Random(s_Random), mode);
                    character.SetWeapon(WeaponRules.Random(s_Random), mode);
                    // Los bots no cambian de mano: si tienen arma, la llevan a la vista.
                    character.ServerSetFirearmDrawn(true);
                }

                return;
            }

            if (string.IsNullOrEmpty(playerId)) return;
            _ = FetchAsync(character, playerId, mode);
        }

        static async Task FetchAsync(ServerCharacter character, string playerId, GameMode mode)
        {
            var facade = DedicatedServerBootstrapper.Current?.Facade;
            if (facade == null) return;

            var response = await facade.GetOutfitsAsync(new[] { playerId });
            // El personaje pudo haberse ido mientras tanto (desconexion, fin de partida).
            if (response?.outfits == null || character == null) return;

            foreach (var outfit in response.outfits)
            {
                if (outfit.player_id != playerId) continue;
                var parsed = WardrobeRules.FromIds(outfit.items);
                character.SetOutfit(parsed, mode);
                if (!parsed.IsEmpty) Debug.Log($"[Ropa] {playerId} entra vestido ({parsed.Key:X8}).");
            }
        }
    }
}
