using System;
using Unity.BossRoom.Gameplay.Actions;
using UnityEngine;

namespace Unity.BossRoom.Gameplay.GameplayObjects.Character
{
    /// <summary>
    /// Lo unico que el gameplay necesita saber del input del jugador: que alguien pidio una
    /// accion, y que alguien quiere moverse a un punto.
    /// </summary>
    /// <remarks>
    /// Existe para cortar la dependencia al reves. El productor de estos eventos es
    /// <c>ClientInputSender</c>, que vive del lado de la UI porque lee joystick, teclado y
    /// punteros; sus consumidores —<c>ClientCharacter</c> y las acciones de apuntado— son
    /// gameplay puro. Sin esta interfaz el assembly de gameplay tendria que referenciar al de
    /// UI, y como la UI ya referencia al gameplay, eso es un ciclo y Unity no lo compila.
    ///
    /// Se resuelve con <c>GetComponent</c>/<c>TryGetComponent</c> igual que la clase concreta:
    /// Unity resuelve interfaces sobre los componentes del GameObject.
    /// </remarks>
    public interface IClientInputSource
    {
        /// <summary>El jugador pidio ejecutar una accion.</summary>
        event Action<ActionRequestData> ActionInputEvent;

        /// <summary>El jugador quiere moverse a este punto del mundo.</summary>
        event Action<Vector3> ClientMoveEvent;
    }
}
