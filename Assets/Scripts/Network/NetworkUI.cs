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

    [Header("Подключение по умолчанию")]
    [SerializeField] private string ipAddress = "127.0.0.1";
    [SerializeField] private string portText = "7777";

    [Header("Кастомные ассеты интерфейса (Modern Dark / Amber)")]
    [SerializeField] private Font customFont;
    [SerializeField] private Texture2D mainMenuWallpaper;
    [SerializeField] private Texture2D gameLogo;
    [SerializeField] private Texture2D customPanelBg;
    [SerializeField] private Texture2D customButtonNormal;
    [SerializeField] private Texture2D customButtonHover;
    [SerializeField] private Color accentColor = new Color(0.95f, 0.62f, 0.14f, 1f);

    private GUIStyle panelStyle, cardStyle, titleStyle, subtitleStyle, sectionStyle, labelStyle, hintStyle, errorStyle, buttonStyle, primaryButtonStyle, tabButtonStyle, inputStyle;
    private Texture2D fallbackBackdropTex, pauseTintTex, fallbackPanelTex, fallbackCardTex, fallbackBtnNormalTex, fallbackBtnHoverTex, accentBtnTex, inputFocusTex, accentBarTex, dividerTex;

    private readonly List<HostAddress> hostAddresses = new();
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
        DestroyGeneratedTextures();
    }

    private void OnGUI()
    {
        GUI.depth = -10;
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

        if (listening && (Cursor.lockState == CursorLockMode.Locked || PlayerCamera.IsInventoryOpen || IsLocalPlayerDead(nm)))
        {
            PlayerCamera.IsPointerOverIMGUI = false;
            return;
        }

        DrawScreenBackground(listening);

        if (showSettings) DrawSettingsWindow();
        else if (!listening) DrawMainMenu();
        else DrawSessionPause(nm);
    }

    private static bool IsLocalPlayerDead(NetworkManager nm)
    {
        if (nm.LocalClient == null || nm.LocalClient.PlayerObject == null) return false;
        PlayerController pc = nm.LocalClient.PlayerObject.GetComponent<PlayerController>();
        return pc != null && pc.IsDead;
    }

    private void DrawScreenBackground(bool listening)
    {
        Rect fullScreen = new(0f, 0f, Screen.width, Screen.height);
        if (!listening)
        {
            if (mainMenuWallpaper != null)
            {
                GUI.DrawTexture(fullScreen, mainMenuWallpaper, ScaleMode.ScaleAndCrop);
                GUI.DrawTexture(fullScreen, pauseTintTex);
            }
            else
            {
                GUI.DrawTexture(fullScreen, fallbackBackdropTex, ScaleMode.StretchToFill);
            }
        }
        else
        {
            GUI.DrawTexture(fullScreen, pauseTintTex);
        }
    }
    private void DrawMainMenu()
    {
        GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();

        GUILayout.BeginVertical(panelStyle, GUILayout.Width(440f));
        DrawAccentHeader("ARRTIFACT", "NETWORK INTERFACE // MULTIPLAYER");

        if (gameLogo != null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label(gameLogo, GUILayout.MaxWidth(260f), GUILayout.MaxHeight(86f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
        }

        GUILayout.BeginVertical(cardStyle);
        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical();
        GUILayout.Label("АДРЕС СЕРВЕРА (IP)", sectionStyle);
        ipAddress = GUILayout.TextField(ipAddress, 64, inputStyle, GUILayout.Height(32f));
        GUILayout.EndVertical();

        GUILayout.Space(10f);

        GUILayout.BeginVertical(GUILayout.Width(105f));
        GUILayout.Label("ПОРТ", sectionStyle);
        portText = GUILayout.TextField(portText, 6, inputStyle, GUILayout.Height(32f));
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();

        GUILayout.Space(12f);

        if (!string.IsNullOrEmpty(lastConnectionError))
        {
            GUILayout.Label($"▲ {lastConnectionError}", errorStyle);
            GUILayout.Space(8f);
        }

        if (GUILayout.Button("▶  СОЗДАТЬ СЕССИЮ (HOST)", primaryButtonStyle, GUILayout.Height(40f))) StartHost();
        GUILayout.Space(6f);
        if (DrawMenuButton("◈  ПОДКЛЮЧИТЬСЯ К ИГРЕ (CLIENT)", 38f)) StartClient();
        GUILayout.Space(6f);
        if (DrawMenuButton("⚙  ВЫДЕЛЕННЫЙ СЕРВЕР (SERVER)", 34f)) StartServer();

        GUILayout.Space(12f);
        DrawDivider();
        GUILayout.Space(6f);
        GUILayout.Label("Tailscale: 100.x  •  Radmin VPN: 26.x", hintStyle);
        GUILayout.Label($"BUILD ID: {GetBuildId()}", hintStyle);
        GUILayout.Space(12f);

        GUILayout.BeginHorizontal();
        if (DrawMenuButton("НАСТРОЙКИ", 34f)) showSettings = true;
        GUILayout.Space(8f);
        if (DrawMenuButton("ВЫХОД", 34f)) QuitGame();
        GUILayout.EndHorizontal();

        GUILayout.EndVertical();

        if (Event.current.type == EventType.Repaint)
            UpdatePointerHover(GUILayoutUtility.GetLastRect());

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }

    private void DrawSessionPause(NetworkManager nm)
    {
        GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();

        GUILayout.BeginVertical(panelStyle, GUILayout.Width(450f));
        string mode = nm.IsHost ? "HOST NODE" : nm.IsServer ? "SERVER NODE" : "CLIENT LINK";
        DrawAccentHeader("SYSTEM MENU", $"ARRTIFACT — {mode}");

        GUILayout.BeginVertical(cardStyle);
        if (nm.IsClient && !nm.IsServer)
        {
            if (nm.IsConnectedClient)
            {
                GUILayout.Label("● СТАТУС: СОЕДИНЕНИЕ АКТИВНО", labelStyle);
            }
            else
            {
                float elapsed = Mathf.Max(0f, Time.unscaledTime - clientConnectStartTime);
                GUILayout.Label($"◌ ПОДКЛЮЧЕНИЕ... {elapsed:0} С", labelStyle);
                if (elapsed >= ConnectWarningSeconds)
                    GUILayout.Label("Нет ответа от узла. Проверьте IP, VPN и порт UDP 7777.", errorStyle);
            }
        }

        if (!string.IsNullOrEmpty(lastConnectionError))
            GUILayout.Label($"▲ {lastConnectionError}", errorStyle);

        if (nm.IsServer)
        {
            GUILayout.Label($"Игроков в мире: {nm.ConnectedClientsList.Count}  •  Порт: {portText}", labelStyle);
            GUILayout.Space(6f);
            DrawHostAddresses();
        }
        GUILayout.EndVertical();

        GUILayout.Space(10f);
        GUILayout.Label("WASD — движение  •  F5 — вид (1/3 лицо)  •  Колесо — зум", hintStyle);
        GUILayout.Label("Esc — закрыть меню  •  ЛКМ вне окна — вернуться в игру", hintStyle);
        GUILayout.Space(12f);

        if (!nm.IsServer || nm.IsHost)
        {
            if (GUILayout.Button("▶  ПРОДОЛЖИТЬ ИГРУ", primaryButtonStyle, GUILayout.Height(38f)))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            GUILayout.Space(6f);
        }

        if (DrawMenuButton("⚙  НАСТРОЙКИ СИСТЕМЫ", 36f)) showSettings = true;
        GUILayout.Space(6f);

        if (DrawMenuButton("✖  ВЫЙТИ В ГЛАВНОЕ МЕНЮ", 36f))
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

    private void DrawSettingsWindow()
    {
        GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();

        GUILayout.BeginVertical(panelStyle, GUILayout.Width(450f));
        DrawAccentHeader("CONFIGURATION", "ПАРАМЕТРЫ КЛИЕНТА");

        GUILayout.BeginVertical(cardStyle);
        GUILayout.Label("ЧАСТОТА КАДРОВ (FPS)", sectionStyle);
        GUILayout.Space(4f);
        GUILayout.BeginHorizontal();
        for (int i = 0; i < GameSettings.FpsOptions.Length; i++)
        {
            int fps = GameSettings.FpsOptions[i];
            bool selected = GameSettings.TargetFps == fps;
            GUIStyle style = selected ? tabButtonStyle : buttonStyle;
            if (GUILayout.Button(GameSettings.FpsLabels[i], style, GUILayout.Height(30f)))
                GameSettings.SetTargetFps(fps);
            if (i < GameSettings.FpsOptions.Length - 1) GUILayout.Space(4f);
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(12f);

        GUILayout.Label($"ГРОМКОСТЬ ЗВУКА: {Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%", sectionStyle);
        float newVolume = GUILayout.HorizontalSlider(GameSettings.MasterVolume, 0f, 1f);
        if (!Mathf.Approximately(newVolume, GameSettings.MasterVolume)) GameSettings.SetMasterVolume(newVolume);
        GUILayout.Space(10f);

        GUILayout.Label($"ЧУВСТВИТЕЛЬНОСТЬ МЫШИ: {GameSettings.MouseSensitivity:F2}", sectionStyle);
        float newSens = GUILayout.HorizontalSlider(GameSettings.MouseSensitivity, 0.05f, 0.6f);
        if (!Mathf.Approximately(newSens, GameSettings.MouseSensitivity)) GameSettings.SetMouseSensitivity(newSens);
        GUILayout.Space(10f);

        GUILayout.Label($"ПОЛЕ ЗРЕНИЯ (FOV): {Mathf.RoundToInt(GameSettings.FieldOfView)}°", sectionStyle);
        float newFov = GUILayout.HorizontalSlider(GameSettings.FieldOfView, 60f, 110f);
        if (!Mathf.Approximately(newFov, GameSettings.FieldOfView)) GameSettings.SetFieldOfView(newFov);
        GUILayout.EndVertical();

        GUILayout.Space(10f);

        string fsLabel = GameSettings.Fullscreen ? "РЕЖИМ ЭКРАНА: ПОЛНОЭКРАННЫЙ" : "РЕЖИМ ЭКРАНА: В ОКНЕ";
        if (DrawMenuButton(fsLabel, 34f)) GameSettings.SetFullscreen(!GameSettings.Fullscreen);

        GUILayout.Space(12f);
        if (GUILayout.Button("✔  СОХРАНИТЬ И НАЗАД", primaryButtonStyle, GUILayout.Height(38f)))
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
        Vector2 guiPos = new(screenPos.x, Screen.height - screenPos.y);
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

    private void DrawAccentHeader(string title, string subtitle)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Box(GUIContent.none, new GUIStyle { normal = { background = accentBarTex } }, GUILayout.Width(4f), GUILayout.Height(40f));
        GUILayout.Space(12f);
        GUILayout.BeginVertical();
        GUILayout.Label(title, titleStyle);
        GUILayout.Label(subtitle, subtitleStyle);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.Space(10f);
        DrawDivider();
        GUILayout.Space(10f);
    }

    private void DrawDivider()
    {
        GUILayout.Box(GUIContent.none, new GUIStyle { normal = { background = dividerTex } }, GUILayout.ExpandWidth(true), GUILayout.Height(1f));
    }

    private bool DrawMenuButton(string text, float height)
    {
        return GUILayout.Button(text, buttonStyle, GUILayout.Height(height));
    }
    private void DrawHostAddresses()
    {
        GUILayout.Label("ДОСТУПНЫЕ СЕТЕВЫЕ УЗЛЫ (VPN / LAN)", sectionStyle);
        GUILayout.Space(4f);
        if (hostAddresses.Count == 0) { GUILayout.Label("  IP-адреса не определены", hintStyle); return; }

        int shown = 0;
        foreach (HostAddress ha in hostAddresses)
        {
            if (shown++ >= 5) break;
            string prefix = ha.Kind == AddressKind.Tailscale ? "★ TAILSCALE" : ha.Kind == AddressKind.Radmin ? "★ RADMIN" : ha.InterfaceName;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{prefix}: {ha.Address}", hintStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("КОПИРОВАТЬ", buttonStyle, GUILayout.Width(104f), GUILayout.Height(24f)))
                GUIUtility.systemCopyBuffer = ha.Address;
            GUILayout.EndHorizontal();
            GUILayout.Space(2f);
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
        !string.IsNullOrEmpty(Application.buildGUID) ? Application.buildGUID.Substring(0, Mathf.Min(8, Application.buildGUID.Length)) : (Application.isEditor ? "EDITOR" : "BUILD");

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
        if (panelStyle != null) return;

        Color accentDark = Color.Lerp(accentColor, Color.black, 0.28f);

        fallbackBackdropTex = ArrtifactUITheme.MakeVignetteBackdrop(64, 64, new Color(0.11f, 0.14f, 0.19f, 1f), new Color(0.04f, 0.05f, 0.08f, 1f));
        pauseTintTex = ArrtifactUITheme.MakeSolidTex(new Color(0.04f, 0.05f, 0.08f, 0.62f));

        fallbackPanelTex = ArrtifactUITheme.MakeGradientRoundedTex(64, 64, 12, ArrtifactUITheme.BgTop, ArrtifactUITheme.BgBottom, ArrtifactUITheme.PanelBorder, 1.5f);
        fallbackCardTex = ArrtifactUITheme.MakeGradientRoundedTex(48, 48, 8, new Color(0.13f, 0.16f, 0.21f, 0.85f), new Color(0.09f, 0.11f, 0.15f, 0.90f), new Color(0.22f, 0.26f, 0.34f, 0.70f), 1.0f);

        fallbackBtnNormalTex = ArrtifactUITheme.MakeGradientRoundedTex(48, 48, 8, ArrtifactUITheme.SurfaceTop, ArrtifactUITheme.SurfaceBottom, ArrtifactUITheme.SurfaceBorder, 1.2f);
        fallbackBtnHoverTex = ArrtifactUITheme.MakeGradientRoundedTex(48, 48, 8, ArrtifactUITheme.HoverTop, ArrtifactUITheme.HoverBottom, accentColor, 1.4f);
        accentBtnTex = ArrtifactUITheme.MakeGradientRoundedTex(48, 48, 8, accentColor, accentDark, new Color(1f, 0.82f, 0.45f, 0.85f), 1.2f);
        inputFocusTex = ArrtifactUITheme.MakeGradientRoundedTex(48, 48, 8, new Color(0.18f, 0.22f, 0.29f, 1f), new Color(0.12f, 0.15f, 0.20f, 1f), accentColor, 1.4f);

        accentBarTex = ArrtifactUITheme.MakeGradientRoundedTex(8, 48, 2, accentColor, accentDark, accentColor, 0f);
        dividerTex = ArrtifactUITheme.MakeSolidTex(new Color(0.26f, 0.30f, 0.38f, 0.55f));

        Texture2D panelBg = customPanelBg != null ? customPanelBg : fallbackPanelTex;
        Texture2D btnNorm = customButtonNormal != null ? customButtonNormal : fallbackBtnNormalTex;
        Texture2D btnHov = customButtonHover != null ? customButtonHover : fallbackBtnHoverTex;

        RectOffset slice12 = new(12, 12, 12, 12);
        RectOffset slice8 = new(8, 8, 8, 8);

        panelStyle = new GUIStyle(GUI.skin.box) { font = customFont, normal = { background = panelBg }, border = slice12, padding = new RectOffset(22, 22, 20, 20) };
        cardStyle = new GUIStyle(GUI.skin.box) { font = customFont, normal = { background = fallbackCardTex }, border = slice8, padding = new RectOffset(12, 12, 10, 10) };

        titleStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 21, fontStyle = FontStyle.Bold, normal = { textColor = ArrtifactUITheme.TextPrimary } };
        subtitleStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 11, fontStyle = FontStyle.Bold, normal = { textColor = accentColor } };
        sectionStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 10, fontStyle = FontStyle.Bold, normal = { textColor = ArrtifactUITheme.TextSecondary } };
        labelStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 13, fontStyle = FontStyle.Bold, normal = { textColor = ArrtifactUITheme.TextPrimary } };
        hintStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 11, wordWrap = true, normal = { textColor = ArrtifactUITheme.TextMuted } };
        errorStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 12, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = ArrtifactUITheme.TextDanger } };

        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            font = customFont,
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            border = slice8,
            padding = new RectOffset(14, 14, 4, 4),
            normal = { background = btnNorm, textColor = ArrtifactUITheme.TextPrimary },
            hover = { background = btnHov, textColor = Color.white },
            active = { background = accentBtnTex, textColor = Color.white }
        };

        primaryButtonStyle = new GUIStyle(buttonStyle)
        {
            normal = { background = accentBtnTex, textColor = Color.white },
            hover = { background = accentBtnTex, textColor = Color.white },
            active = { background = btnHov, textColor = Color.white }
        };

        tabButtonStyle = new GUIStyle(buttonStyle)
        {
            alignment = TextAnchor.MiddleCenter,
            normal = { background = accentBtnTex, textColor = Color.white },
            hover = { background = accentBtnTex, textColor = Color.white }
        };

        inputStyle = new GUIStyle(GUI.skin.textField)
        {
            font = customFont,
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            border = slice8,
            padding = new RectOffset(10, 10, 4, 4),
            normal = { background = fallbackBtnNormalTex, textColor = ArrtifactUITheme.TextPrimary },
            focused = { background = inputFocusTex, textColor = Color.white }
        };
    }

    private void DestroyGeneratedTextures()
    {
        if (fallbackBackdropTex != null) Destroy(fallbackBackdropTex);
        if (pauseTintTex != null) Destroy(pauseTintTex);
        if (fallbackPanelTex != null) Destroy(fallbackPanelTex);
        if (fallbackCardTex != null) Destroy(fallbackCardTex);
        if (fallbackBtnNormalTex != null) Destroy(fallbackBtnNormalTex);
        if (fallbackBtnHoverTex != null) Destroy(fallbackBtnHoverTex);
        if (accentBtnTex != null) Destroy(accentBtnTex);
        if (inputFocusTex != null) Destroy(inputFocusTex);
        if (accentBarTex != null) Destroy(accentBarTex);
        if (dividerTex != null) Destroy(dividerTex);
    }
}
