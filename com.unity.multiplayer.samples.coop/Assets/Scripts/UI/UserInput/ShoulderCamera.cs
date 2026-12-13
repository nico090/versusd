using Mirror;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using VersusD.CameraUtils;
using VersusD.Gameplay.UI;

namespace VersusD.Gameplay.UserInput
{
    /// <summary>
    /// La camara al hombro, tipo shooter en tercera persona: detras del personaje y corrida a un
    /// costado, girada con el mouse (o arrastrando en el celular), con la mira en el centro de la
    /// pantalla. Se elige en Ajustes ▸ Controles; la otra opcion es la camara clasica de arriba.
    /// </summary>
    /// <remarks>
    /// <para><b>Convive con la camara orbital.</b> Mientras esta activa apaga el
    /// <see cref="CinemachineBrain"/> de la camara principal y la ubica a mano; al volver a la
    /// clasica lo prende otra vez y Cinemachine retoma donde estaba. Nada del prefab de la
    /// camara se toca.</para>
    ///
    /// <para><b>El giro del celular</b> lo sigue escribiendo <see cref="TouchCameraOrbit"/> en el
    /// eje horizontal de la orbital; aca se toma la diferencia de un frame al otro y se suma. Asi
    /// el gesto de girar es el mismo en las dos camaras.</para>
    ///
    /// <para><b>El cursor</b> se traba en el centro en la PC mientras se juega, y se suelta con
    /// el menu de pausa abierto o con Alt apretado (para tocar algo de la HUD).</para>
    /// </remarks>
    public class ShoulderCamera : MonoBehaviour
    {
        const string k_Arena = "BossRoom";
        const string k_CMCameraTag = "CMCamera";

        /// <summary>Distancia detras del personaje, alto del pivote y corrimiento al hombro, en metros.</summary>
        const float k_Distance = 4.6f;
        const float k_PivotHeight = 1.7f;
        const float k_Shoulder = 0.85f;
        const float k_DefaultPitch = 14f;
        const float k_MinPitch = -30f;
        const float k_MaxPitch = 65f;

        /// <summary>Grados por pixel de mouse con sensibilidad 1.</summary>
        const float k_DegreesPerPixel = 0.12f;

        /// <summary>Grados de angulo de vision que se suman al correr: se lee como velocidad.</summary>
        const float k_SprintFovBoost = 7f;

        /// <summary>Que tan rapido vuelve la camara para atras cuando deja de haber pared.</summary>
        const float k_DistanceRecover = 7f;

        /// <summary>True mientras esta camara manda.</summary>
        public static bool Active { get; private set; }

        /// <summary>El rayo de la mira: del centro de la pantalla hacia adelante.</summary>
        public static Ray AimRay { get; private set; }

        static ShoulderCamera s_Instance;

        float m_Yaw = float.NaN;
        float m_Pitch = k_DefaultPitch;
        float m_LastAxis = float.NaN;
        Vector3 m_Pivot;
        bool m_HasPivot;
        float m_ShoulderNow = k_Shoulder;

        float m_Distance = k_Distance;
        float m_BaseFov = float.NaN;
        float m_KickPending;

        CinemachineBrain m_Brain;
        CinemachineOrbitalFollow m_Orbital;
        CameraController m_Target;
        readonly RaycastHit[] m_Hits = new RaycastHit[8];
        int m_BlockMask;

        public static void Install()
        {
            if (s_Instance != null) return;
            var go = new GameObject(nameof(ShoulderCamera));
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<ShoulderCamera>();
        }

        void Awake()
        {
            m_BlockMask = LayerMask.GetMask("Environment", "Ground", "Default");
        }

        void LateUpdate()
        {
            bool wanted = ControlSettings.Camera == ControlSettings.CameraMode.Hombro
                          && SceneManager.GetActiveScene().name == k_Arena
                          && NetworkClient.active;

            var camera = Camera.main;
            if (wanted && camera != null && ResolveTarget())
            {
                Drive(camera);
                return;
            }

            Stand();
        }

        /// <summary>
        /// Retroceso de un disparo: la mira sube <paramref name="degrees"/> grados, repartidos en
        /// unos frames para que se vea como un golpe y no como un salto. No vuelve sola, como en
        /// los shooters: el jugador la baja.
        /// </summary>
        public static void Kick(float degrees)
        {
            if (s_Instance != null && Active) s_Instance.m_KickPending += degrees;
        }

        /// <summary>Devuelve todo como estaba: Cinemachine manda y el cursor anda suelto.</summary>
        void Stand()
        {
            if (!Active) return;
            Active = false;
            var camera = Camera.main;
            if (camera != null && !float.IsNaN(m_BaseFov)) camera.fieldOfView = m_BaseFov;
            m_BaseFov = float.NaN;
            m_KickPending = 0f;
            CameraOrbitYaw.OverrideYaw = null;
            if (m_Brain != null) m_Brain.enabled = true;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            m_Yaw = float.NaN;
            m_LastAxis = float.NaN;
            m_HasPivot = false;
        }

        bool ResolveTarget()
        {
            if (m_Target == null) m_Target = FindAnyObjectByType<CameraController>();
            if (m_Orbital == null)
            {
                var cm = GameObject.FindGameObjectWithTag(k_CMCameraTag);
                if (cm != null) m_Orbital = cm.GetComponent<CinemachineOrbitalFollow>();
            }

            return m_Target != null;
        }

        void Drive(Camera camera)
        {
            if (m_Brain == null || m_Brain.gameObject != camera.gameObject) m_Brain = camera.GetComponent<CinemachineBrain>();
            if (m_Brain != null && m_Brain.enabled) m_Brain.enabled = false;

            var target = m_Target.transform;
            if (float.IsNaN(m_Yaw))
            {
                // Arranca mirando para donde miraba la camara de antes: el cambio no marea.
                m_Yaw = camera.transform.eulerAngles.y;
                m_Pitch = k_DefaultPitch;
            }

            Look();
            UpdateCursor();
            Fov(camera);

            // El pivote sigue al personaje con un poco de suavizado: un salto o un empujon no
            // sacuden la pantalla.
            var pivotGoal = target.position + Vector3.up * k_PivotHeight;
            m_Pivot = m_HasPivot ? Vector3.Lerp(m_Pivot, pivotGoal, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime)) : pivotGoal;
            m_HasPivot = true;

            float shoulderGoal = ControlSettings.LeftShoulder ? -k_Shoulder : k_Shoulder;
            m_ShoulderNow = Mathf.Lerp(m_ShoulderNow, shoulderGoal, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));

            var rotation = Quaternion.Euler(m_Pitch, m_Yaw, 0f);
            var shoulder = m_Pivot + rotation * new Vector3(m_ShoulderNow, 0f, 0f);
            var wantedPosition = shoulder + rotation * new Vector3(0f, 0f, -k_Distance);

            // Si hay una pared entre el hombro y donde iria la camara, la camara se acerca.
            var back = wantedPosition - shoulder;
            float length = back.magnitude;
            int count = Physics.SphereCastNonAlloc(shoulder, 0.25f, back / Mathf.Max(0.001f, length), m_Hits, length,
                m_BlockMask, QueryTriggerInteraction.Ignore);
            float allowed = length;
            for (int i = 0; i < count; i++)
            {
                if (m_Hits[i].distance > 0f) allowed = Mathf.Min(allowed, m_Hits[i].distance);
            }

            // Hacia adentro al instante (que la pared nunca tape), hacia afuera suave: al pasar
            // junto a una columna la camara ya no pega el salto de ida y vuelta.
            allowed = Mathf.Max(0.6f, allowed);
            m_Distance = allowed < m_Distance
                ? allowed
                : Mathf.Lerp(m_Distance, allowed, 1f - Mathf.Exp(-k_DistanceRecover * Time.unscaledDeltaTime));

            camera.transform.SetPositionAndRotation(shoulder + back.normalized * m_Distance, rotation);
            AimRay = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            CameraOrbitYaw.OverrideYaw = m_Yaw;
            Active = true;
        }

        /// <summary>El giro: mouse en la PC (solo con el cursor trabado) y el eje de la orbital en el celular.</summary>
        void Look()
        {
            if (m_Orbital != null)
            {
                float axis = m_Orbital.HorizontalAxis.Value;
                if (!float.IsNaN(m_LastAxis) && !MouseCameraOrbit.IsActive) m_Yaw += Mathf.DeltaAngle(m_LastAxis, axis);
                m_LastAxis = axis;
            }

            var mouse = Mouse.current;
            if (mouse != null && UnityEngine.Cursor.lockState == CursorLockMode.Locked)
            {
                var delta = mouse.delta.ReadValue() * (k_DegreesPerPixel * ControlSettings.Sensitivity);
                m_Yaw += delta.x;
                m_Pitch += ControlSettings.InvertY ? delta.y : -delta.y;
            }

            // El stick derecho del joystick tambien gira la camara.
            var pad = Gamepad.current;
            if (pad != null)
            {
                var stick = pad.rightStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f)
                {
                    float speed = 160f * ControlSettings.Sensitivity * Time.unscaledDeltaTime;
                    m_Yaw += stick.x * speed;
                    m_Pitch += (ControlSettings.InvertY ? stick.y : -stick.y) * speed;
                }
            }

            // El retroceso: mas de la mitad en el primer frame, el resto enseguida.
            if (m_KickPending > 0.01f)
            {
                float step = m_KickPending * (1f - Mathf.Exp(-30f * Time.unscaledDeltaTime));
                m_KickPending -= step;
                m_Pitch -= step;
            }

            m_Yaw = Mathf.Repeat(m_Yaw, 360f);
            m_Pitch = Mathf.Clamp(m_Pitch, k_MinPitch, k_MaxPitch);
        }

        /// <summary>Un poco mas de angulo de vision al correr, que entra y sale suave.</summary>
        void Fov(Camera camera)
        {
            if (float.IsNaN(m_BaseFov)) m_BaseFov = camera.fieldOfView;
            float goal = m_BaseFov + (ClientInputSender.LocalSprinting ? k_SprintFovBoost : 0f);
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, goal, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
        }

        /// <summary>
        /// El cursor trabado en la PC mientras se juega; suelto con la pausa o con Alt, y siempre
        /// en el celular.
        /// </summary>
        static void UpdateCursor()
        {
            if (Application.isMobilePlatform || Touchscreen.current != null && Mouse.current == null)
            {
                return;
            }

            var keyboard = Keyboard.current;
            bool alt = keyboard != null && (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed);
            bool free = alt || PauseMenuUI.IsAnyOpen || ArenaMapUI.IsOpen || !Application.isFocused;

            var want = free ? CursorLockMode.None : CursorLockMode.Locked;
            if (UnityEngine.Cursor.lockState != want) UnityEngine.Cursor.lockState = want;
            UnityEngine.Cursor.visible = free;
        }

        void OnDisable() => Stand();
    }
}
