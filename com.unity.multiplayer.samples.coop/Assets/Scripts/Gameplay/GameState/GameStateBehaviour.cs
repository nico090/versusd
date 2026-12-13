using System;
using UnityEngine;
using VContainer.Unity;

namespace VersusD.Gameplay.GameState
{
    public enum GameState
    {
        MainMenu,
        CharSelect,
        BossRoom,
        PostGame
    }

    /// <summary>
    /// A special component that represents a discrete game state and its dependencies. The special feature it offers is
    /// that it provides some guarantees that only one such GameState will be running at a time.
    /// </summary>
    /// <remarks>
    /// Q: what is the relationship between a GameState and a Scene?
    /// A: There is a 1-to-many relationship between states and scenes. That is, every scene corresponds to exactly one state,
    ///    but a single state can exist in multiple scenes.
    /// Q: How do state transitions happen?
    /// A: They are driven implicitly by calling NetworkManager.SceneManager.LoadScene in server code. This is
    ///    important, because if state transitions were driven separately from scene transitions, then states that cared what
    ///    scene they ran in would need to carefully synchronize their logic to scene loads.
    /// Q: How many GameStateBehaviours are there?
    /// A: Exactly one on the server and one on the client (on the host a server and client GameStateBehaviour will run concurrently, as
    ///    with other networked prefabs).
    /// Q: If these are MonoBehaviours, how do you have a single state that persists across multiple scenes?
    /// A: Set your Persists property to true. If you transition to another scene that has the same gamestate, the
    ///    current GameState object will live on, and the version in the new scene will auto-destruct to make room for it.
    ///
    /// Important Note: We assume that every Scene has a GameState object. If not, then it's possible that a Persisting game state
    /// will outlast its lifetime (as there is no successor state to clean it up).
    /// </remarks>
    public abstract class GameStateBehaviour : LifetimeScope
    {
        /// <summary>
        /// Does this GameState persist across multiple scenes?
        /// </summary>
        public virtual bool Persists
        {
            get { return false; }
        }

        /// <summary>
        /// What GameState this represents. Server and client specializations of a state should always return the same enum.
        /// </summary>
        public abstract GameState ActiveState { get; }

        /// <summary>
        /// This is the single active GameState object. There can be only one.
        /// </summary>
        private static GameObject s_ActiveStateGO;

        /// <summary>
        /// Nombre de la escena virtual donde Unity deja lo que sobrevive un cambio de escena.
        /// </summary>
        const string k_DontDestroyOnLoadScene = "DontDestroyOnLoad";

        protected override void Awake()
        {
            base.Awake();

            if (Parent != null)
            {
                Parent.Container.Inject(this);
            }
        }

        /// <summary>
        /// Resuelve el scope padre —el ApplicationController— en codigo, sin depender del
        /// <c>parentReference.TypeName</c> que los prefab de estado tienen serializado.
        /// </summary>
        /// <remarks>
        /// Ese TypeName es un string, y el rename de <c>Unity.BossRoom.*</c> a <c>VersusD.*</c>
        /// no lo toco: VContainer lo resuelve a null, el scope se arma huerfano y cada
        /// <c>[Inject]</c> de la escena muere con "No such registration". VContainer consulta
        /// este metodo antes que el TypeName, asi que alcanza con contestar aca.
        ///
        /// El padre es el unico LifetimeScope que sobrevive los cambios de escena y no es un
        /// estado: el ApplicationController, que se manda a DontDestroyOnLoad en su Start.
        /// No se puede nombrar su tipo porque VersusD.ApplicationLifecycle depende de
        /// VersusD.Gameplay y la referencia al reves seria un ciclo de assembly.
        /// </remarks>
        protected override LifetimeScope FindParent()
        {
            var scopes = FindObjectsByType<LifetimeScope>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var scope in scopes)
            {
                // Los estados tambien viven en DontDestroyOnLoad cuando Persists es true, y un
                // scope todavia sin Container no puede ser padre de nadie.
                if (scope == this || scope is GameStateBehaviour || scope.Container == null)
                {
                    continue;
                }

                if (scope.gameObject.scene.name == k_DontDestroyOnLoadScene)
                {
                    return scope;
                }
            }

            return null;
        }

        // Start is called before the first frame update
        protected virtual void Start()
        {
            if (s_ActiveStateGO != null)
            {
                if (s_ActiveStateGO == gameObject)
                {
                    //nothing to do here, if we're already the active state object.
                    return;
                }

                //on the host, this might return either the client or server version, but it doesn't matter which;
                //we are only curious about its type, and its persist state.
                var previousState = s_ActiveStateGO.GetComponent<GameStateBehaviour>();

                if (previousState.Persists && previousState.ActiveState == ActiveState)
                {
                    //we need to make way for the DontDestroyOnLoad state that already exists.
                    Destroy(gameObject);
                    return;
                }

                //otherwise, the old state is going away. Either it wasn't a Persisting state, or it was,
                //but we're a different kind of state. In either case, we're going to be replacing it.
                Destroy(s_ActiveStateGO);
            }

            s_ActiveStateGO = gameObject;
            if (Persists)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        protected override void OnDestroy()
        {
            if (!Persists)
            {
                s_ActiveStateGO = null;
            }
        }
    }
}
