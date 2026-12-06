using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

public class NetworkUI : MonoBehaviour
{
    private const float ConnectWarningSeconds = 20f;

    [SerializeField] private string ipAddress = "127.0.0.1";
    [SerializeField] private string portText = "7777";

    private GUIStyle windowStyle, titleStyle, subtitleStyle, hintStyle, errorStyle, buttonStyle, inputStyle;
    private Texture2D backdropTex, pauseOverlayTex, bgTex, btnNormalTex, btnHoverTex;

    private readonly List<HostAddress> hostAddresses = new List<HostAddress>();
    private bool wasListening;
    private bool showSettings;

    private float nextAddressRefreshTime;

    private NetworkManager subscribedManager;
    private bool clientConnectPending;
    private float clientConnectStartTime;
    private string lastConnectionError;

    private enum AddressKind { Lan, Radmin, Tailscale }

    private struct HostAddress
    {
        public string Address;
        public string InterfaceName;
        public AddressKind Kind;
    }

    private void OnEnable() => Subscribe(NetworkManager.Singleton);

    private void OnDisable()
    {
        Unsubscribe();
        PlayerCamera.IsPointerOverIMGUI = false;
    }

    private void OnDestroy()
    {
        Unsubscribe();
        PlayerCamera.IsPointerOverIMGUI = false;
        if (backdropTex != null) Destroy(backdropTex);
        if (pauseOverlayTex != null) Destroy(pauseOverlayTex);
        if (bgTex != null) Destroy(bgTex);
        if (btnNormalTex != null) Destroy(btnNormalTex);
        if (btnHoverTex != null) Destroy(btnHoverTex);
    }

    private void OnGUI()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
        {
            PlayerCamera.IsPointerOverIMGUI = false;
            return;
        }

        Subscribe(nm);
        EnsureStyles();

        bool listening = nm.IsListening;
        if (listening && (!wasListening || Time.unscaledTime >= nextAddressRefreshTime))
        {
            RefreshHostAddresses();
            nextAddressRefreshTime = Time.unscaledTime + 5f;
        }

        wasListening = listening;
        UpdateConnectionState(nm, listening);

        if (listening && (Cursor.lockState == CursorLockMode.Locked || PlayerCamera.IsInventoryOpen))
        {
            PlayerCamera.IsPointerOverIMGUI = false;
            return;
        }


        // Фон на весь экран: полностью скрывает сцену в главном меню и слегка затемняет в паузе
        Texture2D screenBg = listening ? pauseOverlayTex : backdropTex;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), screenBg);

        if (showSettings) DrawSettingsMenu();
        else if (!listening) DrawMainMenu();
        else DrawSessionMenu(nm);
    }

    private void DrawMainMenu()
    {
        GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();

        GUILayout.BeginVertical(windowStyle, GUILayout.Width(440f));
        GUILayout.Space(6f);
        GUILayout.Label("ARRTIFACT", titleStyle);
        GUILayout.Label("Multiplayer Prototype", subtitleStyle);
        GUILayout.Space(14f);

        GUILayout.Label("IP сервера (для подключения):");
        ipAddress = GUILayout.TextField(ipAddress, 64, inputStyle, GUILayout.Height(28f));
        GUILayout.Space(6f);

        GUILayout.Label("Порт:");
        portText = GUILayout.TextField(portText, 6, inputStyle, GUILayout.Width(100f), GUILayout.Height(28f));
        GUILayout.Space(12f);

        if (!string.IsNullOrEmpty(lastConnectionError))
        {
            GUILayout.Label(lastConnectionError, errorStyle);
            GUILayout.Space(6f);
        }

        if (GUILayout.Button("Host (сервер + игрок)", buttonStyle, GUILayout.Height(34f))) StartHost();
        GUILayout.Space(4f);
        if (GUILayout.Button("Client (подключиться)", buttonStyle, GUILayout.Height(34f))) StartClient();
        GUILayout.Space(4f);
        if (GUILayout.Button("Server (без игрока)", buttonStyle, GUILayout.Height(34f))) StartServer();

        GUILayout.Space(12f);
        GUILayout.Label("Tailscale: адрес хоста 100.x • Radmin VPN: 26.x", hintStyle);
        GUILayout.Label($"Сборка: {GetBuildId()}", hintStyle);
        GUILayout.Space(10f);

        if (GUILayout.Button("Настройки", buttonStyle, GUILayout.Height(30f)))
        {
            showSettings = true;
        }
        GUILayout.Space(4f);

        if (GUILayout.Button("Выйти из игры", buttonStyle, GUILayout.Height(30f))) QuitGame();

        GUILayout.EndVertical();

        if (Event.current.type == EventType.Repaint)
            UpdatePointerHover(GUILayoutUtility.GetLastRect());

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }

    private void DrawSessionMenu(NetworkManager nm)
    {
        GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();

        GUILayout.BeginVertical(windowStyle, GUILayout.Width(450f));
        string mode = nm.IsHost ? "Host" : nm.IsServer ? "Server" : "Client";
        GUILayout.Label($"Arrtifact — {mode}", titleStyle);
        GUILayout.Space(8f);

        if (nm.IsClient && !nm.IsServer)
        {
            if (nm.IsConnectedClient) GUILayout.Label("Статус: подключено");
            else
            {
                float elapsed = Mathf.Max(0f, Time.unscaledTime - clientConnectStartTime);
                GUILayout.Label($"Подключение... {elapsed:0} с");
                if (elapsed >= ConnectWarningSeconds)
                    GUILayout.Label("Долго нет ответа. Проверьте IP хоста, VPN и порт UDP 7777.", hintStyle);
            }
        }

        if (!string.IsNullOrEmpty(lastConnectionError)) GUILayout.Label(lastConnectionError, errorStyle);

        if (nm.IsServer)
        {
            GUILayout.Label($"Клиентов: {nm.ConnectedClientsList.Count}");
            GUILayout.Label($"Порт: {portText}");
            DrawHostAddresses();
            GUILayout.Label("Разрешите UDP 7777 в брандмауэре Windows", hintStyle);
        }

        GUILayout.Space(8f);
        GUILayout.Label("WASD — движение, мышь — камера, F5 — вид (1/3 лицо)", hintStyle);
        GUILayout.Label("Колесо — зум, Esc — закрыть меню, ЛКМ мимо окна — в игру", hintStyle);
        GUILayout.Space(12f);

        if (!nm.IsServer || nm.IsHost)
        {
            if (GUILayout.Button("Продолжить игру", buttonStyle, GUILayout.Height(32f)))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            GUILayout.Space(4f);
        }

        if (GUILayout.Button("Настройки", buttonStyle, GUILayout.Height(32f)))
        {
            showSettings = true;
        }
        GUILayout.Space(4f);


        if (GUILayout.Button("Отключиться (в главное меню)", buttonStyle, GUILayout.Height(32f)))
        {
            lastConnectionError = null;
            nm.Shutdown();
        }
        GUILayout.EndVertical();

        if (Event.current.type == EventType.Repaint)
            UpdatePointerHover(GUILayoutUtility.GetLastRect());

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }
    private void DrawSettingsMenu()
    {
        GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();

        GUILayout.BeginVertical(windowStyle, GUILayout.Width(440f));
        GUILayout.Label("НАСТРОЙКИ", titleStyle);
        GUILayout.Space(12f);

        // 1. Выбор частоты кадров (30 / 60 / 120 / Без лимита)
        GUILayout.Label("Частота кадров (FPS):");
        GUILayout.BeginHorizontal();
        for (int i = 0; i < GameSettings.FpsOptions.Length; i++)
        {
            int fps = GameSettings.FpsOptions[i];
            bool selected = GameSettings.TargetFps == fps;
            string label = selected ? $"[ {GameSettings.FpsLabels[i]} ]" : GameSettings.FpsLabels[i];

            if (GUILayout.Button(label, buttonStyle, GUILayout.Height(28f)))
            {
                GameSettings.SetTargetFps(fps);
            }
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(10f);

        // 2. Громкость звука
        GUILayout.Label($"Громкость звука: {Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%");
        float newVolume = GUILayout.HorizontalSlider(GameSettings.MasterVolume, 0f, 1f);
        if (!Mathf.Approximately(newVolume, GameSettings.MasterVolume))
        {
            GameSettings.SetMasterVolume(newVolume);
        }
        GUILayout.Space(10f);

        // 3. Чувствительность мыши
        GUILayout.Label($"Чувствительность мыши: {GameSettings.MouseSensitivity:F2}");
        float newSens = GUILayout.HorizontalSlider(GameSettings.MouseSensitivity, 0.05f, 0.6f);
        if (!Mathf.Approximately(newSens, GameSettings.MouseSensitivity))
        {
            GameSettings.SetMouseSensitivity(newSens);
        }
        GUILayout.Space(10f);

        // 4. Поле зрения (FOV)
        GUILayout.Label($"Поле зрения (FOV): {Mathf.RoundToInt(GameSettings.FieldOfView)}°");
        float newFov = GUILayout.HorizontalSlider(GameSettings.FieldOfView, 60f, 110f);
        if (!Mathf.Approximately(newFov, GameSettings.FieldOfView))
        {
            GameSettings.SetFieldOfView(newFov);
        }
        GUILayout.Space(10f);

        // 5. Полноэкранный режим
        string fsLabel = GameSettings.Fullscreen ? "Экран: Полноэкранный" : "Экран: В окне";
        if (GUILayout.Button(fsLabel, buttonStyle, GUILayout.Height(28f)))
        {
            GameSettings.SetFullscreen(!GameSettings.Fullscreen);
        }

        GUILayout.Space(14f);

        if (GUILayout.Button("Сохранить и назад", buttonStyle, GUILayout.Height(34f)))
        {
            GameSettings.Save();
            showSettings = false;
        }

        GUILayout.EndVertical();

        if (Event.current.type == EventType.Repaint)
            UpdatePointerHover(GUILayoutUtility.GetLastRect());

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }

    private void UpdatePointerHover(Rect rect)
    {
        Vector2 screenPos = Mouse.current != null ? Mouse.current.position.ReadValue() : (Vector2)Input.mousePosition;
        Vector2 guiPos = new Vector2(screenPos.x, Screen.height - screenPos.y);
        PlayerCamera.IsPointerOverIMGUI = rect.Contains(guiPos);
    }

    private static void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public void StartHost()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm.IsListening || !TryGetPort(out ushort port) || !TryGetTransport(nm, out UnityTransport t)) return;

        PrepareTransport(t);
        t.SetConnectionData("127.0.0.1", port, "0.0.0.0");
        ResetConnectionState();

        if (!nm.StartHost()) lastConnectionError = "Не удалось запустить Host. Проверьте порт.";
    }

    public void StartClient()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm.IsListening) return;

        string address = NormalizeAddress(ipAddress);
        if (string.IsNullOrEmpty(address)) address = "127.0.0.1";
        if (!TryGetPort(out ushort port) || !TryGetTransport(nm, out UnityTransport t)) return;

        PrepareTransport(t);
        t.SetConnectionData(address, port);
        ResetConnectionState();

        if (!nm.StartClient()) lastConnectionError = "Не удалось запустить клиент.";
    }

    public void StartServer()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm.IsListening || !TryGetPort(out ushort port) || !TryGetTransport(nm, out UnityTransport t)) return;

        PrepareTransport(t);
        t.SetConnectionData("127.0.0.1", port, "0.0.0.0");
        ResetConnectionState();

        if (!nm.StartServer()) lastConnectionError = "Не удалось запустить сервер. Проверьте порт.";
    }

    public void ApplyCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        string mode = null;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (Matches(arg, "-host", "--host")) mode = "host";
            else if (Matches(arg, "-client", "--client")) mode = "client";
            else if (Matches(arg, "-server", "--server")) mode = "server";
            else if (TryReadValue(args, ref i, "-ip", "--ip", out string ip)) ipAddress = ip;
            else if (TryReadValue(args, ref i, "-port", "--port", out string port)) portText = port;
        }

        if (mode == "host") StartHost();
        else if (mode == "client") StartClient();
        else if (mode == "server") StartServer();
    }
    private static bool Matches(string arg, string s, string l) =>
        arg.Equals(s, StringComparison.OrdinalIgnoreCase) || arg.Equals(l, StringComparison.OrdinalIgnoreCase);

    private static bool TryReadValue(string[] args, ref int i, string s, string l, out string val)
    {
        val = null;
        string arg = args[i];
        if (Matches(arg, s, l))
        {
            if (i + 1 >= args.Length) return false;
            val = args[++i];
            return true;
        }
        if (arg.StartsWith(s + "=", StringComparison.OrdinalIgnoreCase)) { val = arg.Substring(s.Length + 1); return true; }
        if (arg.StartsWith(l + "=", StringComparison.OrdinalIgnoreCase)) { val = arg.Substring(l.Length + 1); return true; }
        return false;
    }

    private static bool TryGetTransport(NetworkManager nm, out UnityTransport t)
    {
        t = (nm.NetworkConfig?.NetworkTransport as UnityTransport) ?? nm.GetComponent<UnityTransport>();
        if (t != null)
        {
            if (nm.NetworkConfig != null && nm.NetworkConfig.NetworkTransport == null)
                nm.NetworkConfig.NetworkTransport = t;
            return true;
        }
        Debug.LogError("[Arrtifact] Не настроен UnityTransport.");
        return false;
    }

    private static void PrepareTransport(UnityTransport t)
    {
        if (t.HeartbeatTimeoutMS < 1000) t.HeartbeatTimeoutMS = 1000;
        if (t.ConnectTimeoutMS < 1000) t.ConnectTimeoutMS = 1000;
        if (t.DisconnectTimeoutMS < 30000) t.DisconnectTimeoutMS = 30000;
        if (t.MaxConnectAttempts <= 0 || t.MaxConnectAttempts > 30) t.MaxConnectAttempts = 30;
    }

    private void Subscribe(NetworkManager nm)
    {
        if (nm == null || nm == subscribedManager) return;
        Unsubscribe();
        subscribedManager = nm;
        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnected;
        nm.OnTransportFailure += OnTransportFailure;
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
        if (NetworkManager.Singleton != null && clientId == NetworkManager.Singleton.LocalClientId)
        {
            clientConnectPending = false;
            lastConnectionError = null;
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm.ShutdownInProgress || nm.IsServer) return;
        string reason = string.IsNullOrWhiteSpace(nm.DisconnectReason) ? "причина не указана" : nm.DisconnectReason;
        clientConnectPending = false;
        lastConnectionError = $"Не удалось подключиться: {reason}";
    }

    private void OnTransportFailure() => lastConnectionError = "Ошибка транспорта. Проверьте Console.";

    private void UpdateConnectionState(NetworkManager nm, bool listening)
    {
        bool connecting = listening && nm.IsClient && !nm.IsServer && !nm.IsConnectedClient;
        if (connecting)
        {
            if (!clientConnectPending) { clientConnectPending = true; clientConnectStartTime = Time.unscaledTime; lastConnectionError = null; }
            return;
        }
        if (nm.IsConnectedClient) { clientConnectPending = false; return; }
        if (!listening && clientConnectPending)
        {
            clientConnectPending = false;
            if (string.IsNullOrEmpty(lastConnectionError)) lastConnectionError = "Соединение не установлено.";
        }
    }

    private void ResetConnectionState() { clientConnectPending = false; lastConnectionError = null; }
    private void DrawHostAddresses()
    {
        GUILayout.Label("IP для подключения (Tailscale / Radmin VPN / LAN):");
        if (hostAddresses.Count == 0) { GUILayout.Label("  IP не определены", hintStyle); return; }

        int shown = 0;
        foreach (HostAddress ha in hostAddresses)
        {
            if (shown++ >= 6) break;
            string label = ha.Kind == AddressKind.Tailscale ? $"★ Tailscale: {ha.Address}"
                : ha.Kind == AddressKind.Radmin ? $"★ Radmin VPN: {ha.Address}"
                : $"{ha.InterfaceName}: {ha.Address}";

            GUILayout.BeginHorizontal();
            GUILayout.Label(label, hintStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("Копировать", buttonStyle, GUILayout.Width(95f), GUILayout.Height(22f)))
                GUIUtility.systemCopyBuffer = ha.Address;
            GUILayout.EndHorizontal();
        }
    }

    private void RefreshHostAddresses()
    {
        hostAddresses.Clear();
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                bool ts = ni.Name.IndexOf("tailscale", StringComparison.OrdinalIgnoreCase) >= 0 || ni.Description.IndexOf("tailscale", StringComparison.OrdinalIgnoreCase) >= 0;
                bool rad = ni.Name.IndexOf("radmin", StringComparison.OrdinalIgnoreCase) >= 0 || ni.Description.IndexOf("radmin", StringComparison.OrdinalIgnoreCase) >= 0;

                foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
                {
                    if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string addr = u.Address.ToString();
                    if (addr.StartsWith("127.") || addr.StartsWith("169.254.") || hostAddresses.Exists(e => e.Address == addr)) continue;
                    AddressKind kind = (ts || IsTailscaleAddress(addr)) ? AddressKind.Tailscale : rad ? AddressKind.Radmin : AddressKind.Lan;
                    hostAddresses.Add(new HostAddress { Address = addr, InterfaceName = ni.Name, Kind = kind });
                }
            }
        }
        catch { }
        hostAddresses.Sort((l, r) => ((int)r.Kind).CompareTo((int)l.Kind));
    }

    private static bool IsTailscaleAddress(string addr)
    {
        string[] p = addr.Split('.');
        return p.Length == 4 && int.TryParse(p[0], out int a) && int.TryParse(p[1], out int b) && a == 100 && b >= 64 && b <= 127;
    }

    private static string GetBuildId() =>
        !string.IsNullOrEmpty(Application.buildGUID) ? Application.buildGUID.Substring(0, Mathf.Min(8, Application.buildGUID.Length)) : (Application.isEditor ? "editor" : "unknown");

    private string NormalizeAddress(string input)
    {
        string addr = string.IsNullOrWhiteSpace(input) ? string.Empty : input.Trim();
        int colon = addr.LastIndexOf(':');
        if (colon > 0 && addr.IndexOf(':') == colon && ushort.TryParse(addr.Substring(colon + 1), out ushort p) && p != 0)
        {
            portText = p.ToString();
            addr = addr.Substring(0, colon).Trim();
        }
        return addr;
    }

    private bool TryGetPort(out ushort port)
    {
        if (!ushort.TryParse(portText, out port) || port == 0) { lastConnectionError = $"Некорректный порт: \"{portText}\"."; port = 7777; return false; }
        return true;
    }

    private void EnsureStyles()
    {
        if (windowStyle != null) return;
        backdropTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 1f));
        pauseOverlayTex = MakeTex(new Color(0f, 0f, 0f, 0.55f));
        bgTex = MakeTex(new Color(0.11f, 0.12f, 0.15f, 0.96f));
        btnNormalTex = MakeTex(new Color(0.2f, 0.22f, 0.27f, 1f));
        btnHoverTex = MakeTex(new Color(0.3f, 0.34f, 0.41f, 1f));

        windowStyle = new GUIStyle(GUI.skin.box) { normal = { background = bgTex }, padding = new RectOffset(18, 18, 14, 16) };
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        subtitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.65f, 0.7f, 0.78f) } };
        hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true, normal = { textColor = new Color(0.72f, 0.75f, 0.8f) } };
        errorStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true, normal = { textColor = new Color(1f, 0.45f, 0.45f) } };
        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, normal = { background = btnNormalTex, textColor = Color.white }, hover = { background = btnHoverTex, textColor = Color.white }, active = { background = btnHoverTex, textColor = Color.white } };
        inputStyle = new GUIStyle(GUI.skin.textField) { fontSize = 13, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 4, 4) };
    }

    private static Texture2D MakeTex(Color c) { Texture2D t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }
}
