using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// UI для запуска Host / Client / Server и ввода IP-адреса.
/// При запуске сервера показывает локальные IPv4-адреса, чтобы было удобно
/// подключаться через Radmin VPN или локальную сеть.
/// </summary>
public class NetworkUI : MonoBehaviour
{
    [SerializeField] private string ipAddress = "127.0.0.1";
    [SerializeField] private string portText = "7777";

    private GUIStyle titleStyle;
    private GUIStyle hintStyle;

    private readonly List<HostAddress> hostAddresses = new List<HostAddress>();
    private bool wasListening;
    private float nextAddressRefreshTime;

    private struct HostAddress
    {
        public string Address;
        public string InterfaceName;
        public bool IsRadmin;
    }

    private void OnGUI()
    {
        // Layout-контекст может быть недоступен до инициализации NetworkManager,
        // проверяем наличие синглтона, чтобы не открывать layout-группы без закрытия.
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null) return;

        EnsureStyles();

        bool listening = networkManager.IsListening;
        if (listening && (!wasListening || Time.unscaledTime >= nextAddressRefreshTime))
        {
            RefreshHostAddresses();
            nextAddressRefreshTime = Time.unscaledTime + 5f;
        }

        wasListening = listening;

        float height;
        if (!listening)
        {
            height = 300f;
        }
        else if (networkManager.IsServer)
        {
            height = 270f + Mathf.Min(hostAddresses.Count, 5) * 21f;
        }
        else
        {
            height = 200f;
        }

        GUILayout.BeginArea(new Rect(12f, 12f, 390f, height), GUI.skin.box);
        GUILayout.Label("Arrtifact — Multiplayer", titleStyle);
        GUILayout.Space(4f);

        if (!listening)
        {
            GUILayout.Label("IP сервера (для подключения):");
            ipAddress = GUILayout.TextField(ipAddress, 64, GUILayout.Width(350f));

            GUILayout.Label("Порт:");
            portText = GUILayout.TextField(portText, 6, GUILayout.Width(90f));

            GUILayout.Space(6f);

            if (GUILayout.Button("Host (сервер + игрок)")) StartHost();
            if (GUILayout.Button("Client (подключиться)")) StartClient();
            if (GUILayout.Button("Server (без игрока)")) StartServer();
        }
        else
        {
            string mode = networkManager.IsHost ? "Host" : networkManager.IsServer ? "Server" : "Client";
            GUILayout.Label($"Режим: {mode}");

            if (networkManager.IsClient && !networkManager.IsConnectedClient)
            {
                GUILayout.Label("Подключение...");
            }

            if (networkManager.IsServer)
            {
                GUILayout.Label($"Клиентов: {networkManager.ConnectedClientsList.Count}");
                GUILayout.Label($"Порт: {portText}");
                DrawHostAddresses();
                GUILayout.Label("Если клиент не подключается — разрешите UDP 7777 в брандмауэре", hintStyle);
            }

            GUILayout.Label("WASD — движение, мышь — камера", hintStyle);
            GUILayout.Label("Колесо — зум, Esc — курсор, ЛКМ — камера", hintStyle);

            GUILayout.Space(6f);

            if (GUILayout.Button("Отключиться"))
            {
                networkManager.Shutdown();
            }
        }

        GUILayout.EndArea();
    }

    public void StartHost()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || networkManager.IsListening) return;

        if (!TryGetPort(out ushort port)) return;
        if (!TryGetTransport(networkManager, out UnityTransport transport)) return;

        // Слушаем на всех интерфейсах, чтобы к хосту можно было
        // подключиться по Radmin VPN или локальной сети.
        transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");

        if (!networkManager.StartHost())
        {
            Debug.LogError("Не удалось запустить Host. Проверьте, что порт свободен.");
        }
        else
        {
            Debug.Log($"[Arrtifact] Запущен Host, порт {port}.");
        }
    }

    public void StartClient()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || networkManager.IsListening) return;

        if (!TryGetPort(out ushort port)) return;
        if (!TryGetTransport(networkManager, out UnityTransport transport)) return;

        string address = string.IsNullOrWhiteSpace(ipAddress) ? "127.0.0.1" : ipAddress.Trim();

        transport.SetConnectionData(address, port);

        if (!networkManager.StartClient())
        {
            Debug.LogError("Не удалось запустить клиент.");
        }
        else
        {
            Debug.Log($"[Arrtifact] Клиент подключается к {address}:{port}.");
        }
    }

    public void StartServer()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || networkManager.IsListening) return;

        if (!TryGetPort(out ushort port)) return;
        if (!TryGetTransport(networkManager, out UnityTransport transport)) return;

        transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");

        if (!networkManager.StartServer())
        {
            Debug.LogError("Не удалось запустить сервер. Проверьте, что порт свободен.");
        }
        else
        {
            Debug.Log($"[Arrtifact] Запущен выделенный сервер, порт {port}.");
        }
    }

    private static UnityTransport GetTransport(NetworkManager networkManager)
    {
        if (networkManager.NetworkConfig != null &&
            networkManager.NetworkConfig.NetworkTransport is UnityTransport configuredTransport)
        {
            return configuredTransport;
        }

        return networkManager.GetComponent<UnityTransport>();
    }

    private static bool TryGetTransport(NetworkManager networkManager, out UnityTransport transport)
    {
        transport = GetTransport(networkManager);

        if (transport != null)
        {
            // Если транспорт есть, но не прописан в конфиге, исправляем это.
            if (networkManager.NetworkConfig != null &&
                networkManager.NetworkConfig.NetworkTransport == null)
            {
                networkManager.NetworkConfig.NetworkTransport = transport;
            }

            return true;
        }

        Debug.LogError(
            "[Arrtifact] Не настроен транспорт. Перезапустите Play — " +
            "PrototypeBootstrap должен автоматически добавить UnityTransport.");
        return false;
    }

    private void DrawHostAddresses()
    {
        GUILayout.Label("IP для подключения (Radmin VPN / LAN):");

        if (hostAddresses.Count == 0)
        {
            GUILayout.Label("  не удалось определить — посмотрите IP в Radmin VPN", hintStyle);
            return;
        }

        int shown = 0;
        foreach (HostAddress hostAddress in hostAddresses)
        {
            if (shown >= 5) break;

            string label = hostAddress.IsRadmin
                ? $"★ Radmin VPN: {hostAddress.Address}"
                : $"{hostAddress.InterfaceName}: {hostAddress.Address}";

            GUILayout.Label(label, hintStyle);
            shown++;
        }
    }

    private void RefreshHostAddresses()
    {
        hostAddresses.Clear();

        try
        {
            foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up) continue;
                if (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                bool isRadmin =
                    networkInterface.Name.IndexOf("radmin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    networkInterface.Description.IndexOf("radmin", StringComparison.OrdinalIgnoreCase) >= 0;

                foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;

                    string address = unicast.Address.ToString();
                    if (address.StartsWith("127.", StringComparison.Ordinal)) continue;
                    if (address.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                    if (hostAddresses.Exists(existing => existing.Address == address)) continue;

                    hostAddresses.Add(new HostAddress
                    {
                        Address = address,
                        InterfaceName = networkInterface.Name,
                        IsRadmin = isRadmin
                    });
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Arrtifact] Не удалось получить список локальных IP: {exception.Message}");
        }

        // Radmin VPN — первым, чтобы адрес было легко найти.
        hostAddresses.Sort((left, right) =>
        {
            int byRadmin = right.IsRadmin.CompareTo(left.IsRadmin);
            return byRadmin != 0
                ? byRadmin
                : string.Compare(left.InterfaceName, right.InterfaceName, StringComparison.OrdinalIgnoreCase);
        });
    }

    private bool TryGetPort(out ushort port)
    {
        if (!ushort.TryParse(portText, out port) || port == 0)
        {
            Debug.LogError($"Некорректный порт: \"{portText}\". Укажите число от 1 до 65535.");
            port = 7777;
            return false;
        }

        return true;
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold
        };

        hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            wordWrap = true
        };
    }
}
