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
/// подключаться через Tailscale, Radmin VPN или локальную сеть.
/// </summary>
public class NetworkUI : MonoBehaviour
{
    private const float ConnectWarningSeconds = 20f;

    [SerializeField] private string ipAddress = "127.0.0.1";
    [SerializeField] private string portText = "7777";

    private GUIStyle titleStyle;
    private GUIStyle hintStyle;
    private GUIStyle errorStyle;

    private readonly List<HostAddress> hostAddresses = new List<HostAddress>();
    private bool wasListening;
    private float nextAddressRefreshTime;

    private NetworkManager subscribedManager;
    private bool clientConnectPending;
    private float clientConnectStartTime;
    private string lastConnectionError;

    private enum AddressKind
    {
        Lan,
        Radmin,
        Tailscale
    }

    private struct HostAddress
    {
        public string Address;
        public string InterfaceName;
        public AddressKind Kind;
    }

    private void OnEnable()
    {
        Subscribe(NetworkManager.Singleton);
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void OnGUI()
    {
        // Layout-контекст может быть недоступен до инициализации NetworkManager,
        // проверяем наличие синглтона, чтобы не открывать layout-группы без закрытия.
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null) return;

        Subscribe(networkManager);
        EnsureStyles();

        bool listening = networkManager.IsListening;
        if (listening && (!wasListening || Time.unscaledTime >= nextAddressRefreshTime))
        {
            RefreshHostAddresses();
            nextAddressRefreshTime = Time.unscaledTime + 5f;
        }

        wasListening = listening;

        UpdateConnectionState(networkManager, listening);

        float height;
        if (!listening)
        {
            height = 360f;
        }
        else if (networkManager.IsServer)
        {
            height = 340f + Mathf.Min(hostAddresses.Count, 6) * 24f;
        }
        else
        {
            height = 240f;
        }

        GUILayout.BeginArea(new Rect(12f, 12f, 440f, height), GUI.skin.box);
        GUILayout.Label("Arrtifact — Multiplayer", titleStyle);
        GUILayout.Space(4f);

        if (!listening)
        {
            DrawMenu(networkManager);
        }
        else
        {
            DrawSession(networkManager);
        }

        GUILayout.EndArea();
    }

    private void DrawMenu(NetworkManager networkManager)
    {
        GUILayout.Label("IP сервера (для подключения):");
        ipAddress = GUILayout.TextField(ipAddress, 64, GUILayout.Width(400f));

        GUILayout.Label("Порт:");
        portText = GUILayout.TextField(portText, 6, GUILayout.Width(90f));

        GUILayout.Space(6f);

        if (!string.IsNullOrEmpty(lastConnectionError))
        {
            GUILayout.Label(lastConnectionError, errorStyle);
        }

        if (GUILayout.Button("Host (сервер + игрок)")) StartHost();
        if (GUILayout.Button("Client (подключиться)")) StartClient();
        if (GUILayout.Button("Server (без игрока)")) StartServer();

        GUILayout.Space(4f);
        GUILayout.Label("Tailscale: адрес хоста 100.x • Radmin VPN: 26.x", hintStyle);
        GUILayout.Label($"Сборка: {GetBuildId()}", hintStyle);
    }

    private void DrawSession(NetworkManager networkManager)
    {
        string mode = networkManager.IsHost ? "Host" : networkManager.IsServer ? "Server" : "Client";
        GUILayout.Label($"Режим: {mode}");

        if (networkManager.IsClient && !networkManager.IsServer)
        {
            if (networkManager.IsConnectedClient)
            {
                GUILayout.Label("Статус: подключено");
            }
            else
            {
                float elapsed = Mathf.Max(0f, Time.unscaledTime - clientConnectStartTime);
                GUILayout.Label($"Подключение... {elapsed:0} с");

                if (elapsed >= ConnectWarningSeconds)
                {
                    GUILayout.Label(
                        "Долго нет ответа. Проверьте IP хоста (100.x для Tailscale), " +
                        "Tailscale/Radmin и UDP 7777 в брандмауэре.",
                        hintStyle);
                }
            }
        }

        if (!string.IsNullOrEmpty(lastConnectionError))
        {
            GUILayout.Label(lastConnectionError, errorStyle);
        }

        if (networkManager.IsServer)
        {
            GUILayout.Label($"Клиентов: {networkManager.ConnectedClientsList.Count}");
            GUILayout.Label($"Порт: {portText}");
            DrawHostAddresses();
            GUILayout.Label("Разрешите UDP 7777 в брандмауэре Windows (все профили)", hintStyle);
        }

        GUILayout.Label("WASD — движение, мышь — камера", hintStyle);
        GUILayout.Label("Колесо — зум, Esc — курсор, ЛКМ — камера", hintStyle);

        GUILayout.Space(6f);

        if (GUILayout.Button("Отключиться"))
        {
            lastConnectionError = null;
            networkManager.Shutdown();
        }
    }

    public void StartHost()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || networkManager.IsListening) return;

        if (!TryGetPort(out ushort port)) return;
        if (!TryGetTransport(networkManager, out UnityTransport transport)) return;

        PrepareTransport(transport);

        // Слушаем на всех интерфейсах, чтобы к хосту можно было
        // подключиться по Tailscale, Radmin VPN или локальной сети.
        transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");

        ResetConnectionState();

        if (!networkManager.StartHost())
        {
            lastConnectionError = "Не удалось запустить Host. Проверьте, что порт свободен.";
            Debug.LogError($"[Arrtifact] {lastConnectionError}");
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

        // Разрешаем ввести "100.x.y.z:7777" в одно поле.
        string address = NormalizeAddress(ipAddress);
        if (string.IsNullOrEmpty(address)) address = "127.0.0.1";

        if (!TryGetPort(out ushort port)) return;
        if (!TryGetTransport(networkManager, out UnityTransport transport)) return;

        PrepareTransport(transport);
        transport.SetConnectionData(address, port);

        ResetConnectionState();

        if (!networkManager.StartClient())
        {
            lastConnectionError = "Не удалось запустить клиент.";
            Debug.LogError($"[Arrtifact] {lastConnectionError}");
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

        PrepareTransport(transport);
        transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");

        ResetConnectionState();

        if (!networkManager.StartServer())
        {
            lastConnectionError = "Не удалось запустить сервер. Проверьте, что порт свободен.";
            Debug.LogError($"[Arrtifact] {lastConnectionError}");
        }
        else
        {
            Debug.Log($"[Arrtifact] Запущен выделенный сервер, порт {port}.");
        }
    }

    /// <summary>
    /// Автозапуск из командной строки:
    /// Arrtifact.exe -host | -server | -client -ip 100.x.y.z -port 7777
    /// Удобно для выделенного сервера и для проверки соединения без UI.
    /// </summary>
    public void ApplyCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        string mode = null;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];

            if (Matches(arg, "-host", "--host"))
            {
                mode = "host";
            }
            else if (Matches(arg, "-client", "--client"))
            {
                mode = "client";
            }
            else if (Matches(arg, "-server", "--server"))
            {
                mode = "server";
            }
            else if (TryReadValue(args, ref i, "-ip", "--ip", out string ip))
            {
                ipAddress = ip;
            }
            else if (TryReadValue(args, ref i, "-port", "--port", out string port))
            {
                portText = port;
            }
        }

        if (string.IsNullOrEmpty(mode)) return;

        Debug.Log($"[Arrtifact] Автозапуск: {mode}, адрес {ipAddress}, порт {portText}, сборка {GetBuildId()}");

        if (mode == "host")
        {
            StartHost();
        }
        else if (mode == "client")
        {
            StartClient();
        }
        else
        {
            StartServer();
        }
    }

    private static bool Matches(string arg, string shortName, string longName)
    {
        return arg.Equals(shortName, StringComparison.OrdinalIgnoreCase) ||
               arg.Equals(longName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryReadValue(
        string[] args, ref int index, string shortName, string longName, out string value)
    {
        value = null;
        string arg = args[index];

        if (Matches(arg, shortName, longName))
        {
            if (index + 1 >= args.Length) return false;

            value = args[++index];
            return true;
        }

        string shortPrefix = shortName + "=";
        if (arg.StartsWith(shortPrefix, StringComparison.OrdinalIgnoreCase))
        {
            value = arg.Substring(shortPrefix.Length);
            return true;
        }

        string longPrefix = longName + "=";
        if (arg.StartsWith(longPrefix, StringComparison.OrdinalIgnoreCase))
        {
            value = arg.Substring(longPrefix.Length);
            return true;
        }

        return false;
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

    private static void PrepareTransport(UnityTransport transport)
    {
        // Стандартные значения рассчитаны на локальную сеть. Через Tailscale
        // (особенно через DERP-релей) задержка выше, поэтому даём запас.
        if (transport.HeartbeatTimeoutMS < 1000) transport.HeartbeatTimeoutMS = 1000;
        if (transport.ConnectTimeoutMS < 1000) transport.ConnectTimeoutMS = 1000;
        if (transport.DisconnectTimeoutMS < 30000) transport.DisconnectTimeoutMS = 30000;

        if (transport.MaxConnectAttempts <= 0 || transport.MaxConnectAttempts > 30)
        {
            transport.MaxConnectAttempts = 30;
        }
    }

    private void Subscribe(NetworkManager networkManager)
    {
        if (networkManager == null || networkManager == subscribedManager) return;

        Unsubscribe();
        subscribedManager = networkManager;

        networkManager.OnClientConnectedCallback += OnClientConnected;
        networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        networkManager.OnTransportFailure += OnTransportFailure;
    }

    private void Unsubscribe()
    {
        if (subscribedManager == null) return;

        subscribedManager.OnClientConnectedCallback -= OnClientConnected;
        subscribedManager.OnClientDisconnectCallback -= OnClientDisconnected;
        subscribedManager.OnTransportFailure -= OnTransportFailure;
        subscribedManager = null;
    }

    private void OnClientConnected(ulong clientId)
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null) return;

        if (clientId == networkManager.LocalClientId)
        {
            clientConnectPending = false;
            lastConnectionError = null;
            Debug.Log($"[Arrtifact] Подключение установлено (clientId={clientId}).");
        }
        else
        {
            Debug.Log(
                $"[Arrtifact] Клиент {clientId} подключился. " +
                $"Всего клиентов: {networkManager.ConnectedClientsList.Count}.");
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null) return;

        // При штатном Shutdown не показываем ложную ошибку подключения.
        if (networkManager.ShutdownInProgress) return;

        string reason = networkManager.DisconnectReason;
        if (string.IsNullOrWhiteSpace(reason)) reason = "причина не указана";

        if (networkManager.IsServer)
        {
            Debug.LogWarning($"[Arrtifact] Клиент {clientId} отключился: {reason}");
            return;
        }

        clientConnectPending = false;
        lastConnectionError = $"Не удалось подключиться: {reason}";
        Debug.LogWarning($"[Arrtifact] Клиент отключён: {reason}");
    }

    private void OnTransportFailure()
    {
        lastConnectionError = "Ошибка транспорта. Подробности в Player.log / Console.";
        Debug.LogError("[Arrtifact] OnTransportFailure: транспорт сообщил об ошибке.");
    }

    private void UpdateConnectionState(NetworkManager networkManager, bool listening)
    {
        bool connecting = listening &&
                          networkManager.IsClient &&
                          !networkManager.IsServer &&
                          !networkManager.IsConnectedClient;

        if (connecting)
        {
            if (!clientConnectPending)
            {
                clientConnectPending = true;
                clientConnectStartTime = Time.unscaledTime;
                lastConnectionError = null;
            }

            return;
        }

        if (networkManager.IsConnectedClient)
        {
            clientConnectPending = false;
            return;
        }

        if (!listening && clientConnectPending)
        {
            clientConnectPending = false;
            if (string.IsNullOrEmpty(lastConnectionError))
            {
                lastConnectionError = "Соединение не установлено. Проверьте IP хоста и UDP-порт.";
            }
        }
    }

    private void ResetConnectionState()
    {
        clientConnectPending = false;
        lastConnectionError = null;
    }

    private void DrawHostAddresses()
    {
        GUILayout.Label("IP для подключения (Tailscale / Radmin VPN / LAN):");

        if (hostAddresses.Count == 0)
        {
            GUILayout.Label("  не удалось определить — проверьте Tailscale или Radmin VPN", hintStyle);
            return;
        }

        int shown = 0;
        foreach (HostAddress hostAddress in hostAddresses)
        {
            if (shown >= 6) break;

            string label;
            switch (hostAddress.Kind)
            {
                case AddressKind.Tailscale:
                    label = $"★ Tailscale: {hostAddress.Address}";
                    break;
                case AddressKind.Radmin:
                    label = $"★ Radmin VPN: {hostAddress.Address}";
                    break;
                default:
                    label = $"{hostAddress.InterfaceName}: {hostAddress.Address}";
                    break;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(label, hintStyle, GUILayout.ExpandWidth(true));

            if (GUILayout.Button("Копировать", GUILayout.Width(90f)))
            {
                GUIUtility.systemCopyBuffer = hostAddress.Address;
            }

            GUILayout.EndHorizontal();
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

                bool isTailscaleInterface =
                    ContainsIgnoreCase(networkInterface.Name, "tailscale") ||
                    ContainsIgnoreCase(networkInterface.Description, "tailscale");

                bool isRadminInterface =
                    ContainsIgnoreCase(networkInterface.Name, "radmin") ||
                    ContainsIgnoreCase(networkInterface.Description, "radmin");

                foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;

                    string address = unicast.Address.ToString();
                    if (address.StartsWith("127.", StringComparison.Ordinal)) continue;
                    if (address.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                    if (hostAddresses.Exists(existing => existing.Address == address)) continue;

                    AddressKind kind;
                    if (isTailscaleInterface || IsTailscaleAddress(address))
                    {
                        kind = AddressKind.Tailscale;
                    }
                    else if (isRadminInterface)
                    {
                        kind = AddressKind.Radmin;
                    }
                    else
                    {
                        kind = AddressKind.Lan;
                    }

                    hostAddresses.Add(new HostAddress
                    {
                        Address = address,
                        InterfaceName = networkInterface.Name,
                        Kind = kind
                    });
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Arrtifact] Не удалось получить список локальных IP: {exception.Message}");
        }

        // Tailscale — первым, затем Radmin VPN, затем обычная сеть.
        hostAddresses.Sort((left, right) =>
        {
            int byKind = GetKindRank(left.Kind).CompareTo(GetKindRank(right.Kind));
            return byKind != 0
                ? byKind
                : string.Compare(left.InterfaceName, right.InterfaceName, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static int GetKindRank(AddressKind kind)
    {
        switch (kind)
        {
            case AddressKind.Tailscale: return 0;
            case AddressKind.Radmin: return 1;
            default: return 2;
        }
    }

    private static bool IsTailscaleAddress(string address)
    {
        // Tailscale использует диапазон 100.64.0.0/10.
        string[] parts = address.Split('.');
        if (parts.Length != 4) return false;

        if (!int.TryParse(parts[0], out int first) || !int.TryParse(parts[1], out int second))
        {
            return false;
        }

        return first == 100 && second >= 64 && second <= 127;
    }

    private static bool ContainsIgnoreCase(string value, string needle)
    {
        return !string.IsNullOrEmpty(value) &&
               value.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string GetBuildId()
    {
        string guid = Application.buildGUID;
        if (!string.IsNullOrEmpty(guid))
        {
            return guid.Substring(0, Mathf.Min(8, guid.Length));
        }

        return Application.isEditor ? "editor" : "unknown";
    }

    private string NormalizeAddress(string input)
    {
        string address = string.IsNullOrWhiteSpace(input) ? string.Empty : input.Trim();

        // Если пользователь ввёл IPv4:порт в поле адреса — разделяем.
        int colon = address.LastIndexOf(':');
        if (colon > 0 && address.IndexOf(':') == colon)
        {
            string portPart = address.Substring(colon + 1);
            if (ushort.TryParse(portPart, out ushort parsedPort) && parsedPort != 0)
            {
                portText = parsedPort.ToString();
                address = address.Substring(0, colon).Trim();
            }
        }

        return address;
    }

    private bool TryGetPort(out ushort port)
    {
        if (!ushort.TryParse(portText, out port) || port == 0)
        {
            Debug.LogError($"Некорректный порт: \"{portText}\". Укажите число от 1 до 65535.");
            lastConnectionError = $"Некорректный порт: \"{portText}\".";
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

        errorStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            wordWrap = true,
            normal = { textColor = new Color(1f, 0.45f, 0.45f) }
        };
    }
}
