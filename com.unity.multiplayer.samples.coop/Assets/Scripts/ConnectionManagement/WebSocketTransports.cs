using System;
using kcp2k;
using Mirror;
using Mirror.SimpleWeb;
using UnityEngine;

namespace VersusD.ConnectionManagement
{
    /// <summary>
    /// El puente para jugar desde el navegador: un build WebGL no puede abrir sockets UDP, asi que
    /// no puede hablar KCP. Habla WebSocket, y el servidor dedicado escucha las dos cosas a la vez.
    /// </summary>
    /// <remarks>
    /// <para><b>El puerto WebSocket es el de KCP mas <see cref="PortOffset"/>.</b> Asi el master
    /// server sigue publicando un solo puerto por servidor y nadie tiene que sincronizar un dato
    /// nuevo: el navegador lo deriva igual que el servidor. El master server tiene la misma
    /// constante (<c>WEBSOCKET_PORT_OFFSET</c>) para abrir el puerto TCP del contenedor.</para>
    ///
    /// <para>Los componentes se agregan al NetworkManager en runtime y no en <c>Startup.unity</c>:
    /// una escena editada en disco con el Editor abierto no llega al build, y este proyecto ya
    /// resuelve en codigo todo lo que puede.</para>
    ///
    /// <para>El relay (LRM) no anda en el navegador: viaja por KCP. En WebGL solo se juega en
    /// salas dedicadas.</para>
    /// </remarks>
    public static class WebSocketTransports
    {
        /// <summary>Distancia entre el puerto KCP (UDP) y el WebSocket (TCP) de un servidor.</summary>
        public const ushort PortOffset = 10000;

        /// <summary>True si este proceso corre adentro de un navegador.</summary>
        public static bool IsBrowser => Application.platform == RuntimePlatform.WebGLPlayer;

        /// <summary>El puerto WebSocket que corresponde a un puerto KCP.</summary>
        public static ushort PortFor(ushort kcpPort) => (ushort)Math.Min(ushort.MaxValue, kcpPort + PortOffset);

        /// <summary>
        /// Cliente en el navegador: activa el transporte WebSocket apuntando al puerto que
        /// corresponde a <paramref name="kcpPort"/>. Si la pagina se sirve por https, el navegador
        /// solo acepta wss, asi que se usa wss.
        /// </summary>
        public static void ActivateBrowserClient(ushort kcpPort)
        {
            var manager = NetworkManager.singleton;
            if (manager == null) return;

            var swt = Ensure(manager.gameObject);
            swt.port = PortFor(kcpPort);
            swt.clientUseWss = PageIsSecure();
            swt.clientWebsocketSettings = new ClientWebsocketSettings
            {
                ClientPortOption = WebsocketPortOption.DefaultSameAsServer,
            };

            Transport.active = swt;
            manager.transport = swt;
            Debug.Log($"[Web] Cliente WebSocket → {(swt.clientUseWss ? "wss" : "ws")}://…:{swt.port}");
        }

        /// <summary>
        /// Servidor dedicado: escucha KCP en <paramref name="kcpPort"/> y WebSocket en el puerto
        /// derivado, con un <see cref="MultiplexTransport"/> que junta los dos. Llamar antes de
        /// <c>StartServer</c>.
        /// </summary>
        /// <param name="sslCertJson">
        /// Ruta al cert.json de SimpleWebTransport para servir wss directo desde el contenedor, o
        /// null para ws plano (alcanza si el juego web se sirve por http o detras de un proxy).
        /// </param>
        public static void ActivateDedicatedServer(ushort kcpPort, string sslCertJson)
        {
            var manager = NetworkManager.singleton;
            if (manager == null) return;

            var kcp = manager.GetComponent<KcpTransport>();
            if (kcp == null)
            {
                Debug.LogError("[Web] No hay KcpTransport en el NetworkManager: el servidor queda solo con WebSocket.");
            }
            else
            {
                kcp.Port = kcpPort;
            }

            var swt = Ensure(manager.gameObject);
            swt.port = PortFor(kcpPort);
            swt.sslEnabled = !string.IsNullOrEmpty(sslCertJson);
            if (swt.sslEnabled)
            {
                swt.sslCertJson = sslCertJson;
                swt.sslProtocols = System.Security.Authentication.SslProtocols.Tls12;
            }

            // El Multiplex va en un objeto hijo que nace apagado: su Awake protesta si todavia no
            // tiene transportes, y AddComponent sobre un objeto activo lo corre en el acto.
            var host = new GameObject("MultiplexTransport");
            host.SetActive(false);
            host.transform.SetParent(manager.transform, false);
            var multiplex = host.AddComponent<MultiplexTransport>();
            multiplex.transports = kcp != null ? new Transport[] { kcp, swt } : new Transport[] { swt };
            host.SetActive(true);

            Transport.active = multiplex;
            manager.transport = multiplex;
            Debug.Log($"[Web] Servidor escuchando KCP udp/{kcpPort} y WebSocket tcp/{swt.port}" +
                      (swt.sslEnabled ? " (wss)" : " (ws)"));
        }

        static SimpleWebTransport Ensure(GameObject host)
        {
            var swt = host.GetComponent<SimpleWebTransport>();
            return swt != null ? swt : host.AddComponent<SimpleWebTransport>();
        }

        static bool PageIsSecure()
        {
            string url = Application.absoluteURL;
            return !string.IsNullOrEmpty(url) && url.StartsWith("https:", StringComparison.OrdinalIgnoreCase);
        }
    }
}
