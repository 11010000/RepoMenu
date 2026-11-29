using BepInEx;
using Photon.Pun;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace RepoMenu
{
    [BepInPlugin("com.custom.repomenu", "Repo Mod Menu", "4.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        private void Awake()
        {
            Logger.LogInfo("RepoModMenu v4.0 загружен!");
            var host = new GameObject("RepoModMenuHost");
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent(typeof(MenuController));
            UnityEngine.Object.DontDestroyOnLoad(host);
        }
    }

    [DefaultExecutionOrder(-300)]
    public partial class MenuController : MonoBehaviour
    {
        // Состояние меню, анимация и тема
        private bool _isOpen = true;
        private float _menuAnimAlpha = 1f;
        private float _splashTimer = 4.5f;
        private const float SplashDuration = 4.5f;
        private bool _splashStarted = false;
        private bool _splashFinished = false;

        private string _statusMessage = "Готово";
        private float _menuOpacity = 0.96f;

        private int _accentColorIndex = 0;

        // Переключатели функций (Игрок)
        private bool _hadsetBypassOn = false;
        private bool _patchShareOn = false;
        private bool _pingZeroOn = false;
        private bool _infStaminaOn = false;
        private bool _noclipOn = false;
        private bool _godModeOn = false;
        private bool _speedHackOn = false;
        private bool _superGrabOn = false;
        private bool _superJumpOn = false;
        private bool _noFallDamageOn = false;
        private bool _antiRagdollOn = false;
        private bool _infBatteryOn = false;
        private bool _customFovOn = false;
        private bool _noShakeOn = false;
        private bool _orthoCamOn = false;
        private float _orthoSize = 6.0f;

        // Переключатели функций (Мир и Визуал)
        private bool _freezeEnemiesOn = false;
        private bool _unbreakableLootOn = false;
        private bool _fullbrightOn = false;
        private bool _noFogOn = false;
        private bool _enemyAlertOn = true;

        // Переключатели ESP
        private bool _espPlayersOn = false;
        private bool _espEnemiesOn = false;
        private bool _espItemsOn = false;
        private bool _espExtractionOn = false;
        private bool _espTracersOn = false;
        private bool _espTopLootOn = true;
        private float _minItemValueFilter = 0f;

        // Значения ползунков
        private float _speedMultiplier = 2.0f;
        private float _jumpMultiplier = 1.8f;
        private float _grabRangeValue = 25f;
        private float _fovValue = 90f;
        private float _origFov = -1f;

        // Счётчик FPS
        private float _fpsTimer = 0f;
        private int _fpsFrames = 0;
        private int _currentFps = 0;

        // Всплывающие уведомления (Toasts)
        private class ToastItem
        {
            public string Title;
            public string Subtitle;
            public float Timer;
            public float MaxTime;
            public bool IsPositive;
        }
        private readonly List<ToastItem> _toasts = new List<ToastItem>();

        // Система биндов и конфига
        private readonly Dictionary<string, KeyCode> _binds = new Dictionary<string, KeyCode>();
        private string _bindingTargetId = null;
        private string _bindConfigPath;
        private string _mainConfigPath;
        private float _configSaveTimer = 0f;
        private bool _configDirty = false;

        // Кэш объектов сцены
        private float _cacheTimer = 0f;
        private readonly List<Component> _cachedEnemies = new List<Component>();
        private readonly List<Component> _cachedItems = new List<Component>();
        private readonly List<Component> _cachedExtractions = new List<Component>();
        private readonly HashSet<int> _topLootIds = new HashSet<int>();
        private readonly Dictionary<int, float> _lockedItemValues = new Dictionary<int, float>();
        private readonly Dictionary<int, Vector3> _frozenEnemyPositions = new Dictionary<int, Vector3>();
        private PlayerAvatar[] _cachedAvatars = Array.Empty<PlayerAvatar>();

        // Префабы спавна и предупреждение об опасности
        private readonly List<string> _spawnPrefabs = new List<string>();
        private readonly Dictionary<string, GameObject> _spawnPrefabMap = new Dictionary<string, GameObject>();
        private int _selectedSpawnIdx = 0;
        private float _nearestEnemyDist = 999f;

        // Типы и поля рефлексии
        private Type _enemyType;
        private Type _valuableType;
        private Type _extractionType;
        private Type _itemBatteryType;
        private FieldInfo _valuableDollarField;
        private FieldInfo _valuableDollarOrigField;
        private FieldInfo _batteryLifeField;

        private FieldInfo _hostInstalledField;
        private FieldInfo _hostPromptField;
        private MethodInfo _handleCarryMethod;
        private MethodInfo _sendEventMethod;
        private Type _carryFriendType;

        private FieldInfo _voicePingField;
        private FieldInfo _playerPingField;
        private FieldInfo _pingTimerField;
        private FieldInfo _isLocalField;
        private FieldInfo _playerNameField;

        private FieldInfo _clientPosField;
        private FieldInfo _clientPosCurField;

        private FieldInfo _energyCurrentField;
        private FieldInfo _energyStartField;
        private FieldInfo _sprintDrainField;

        private Type _playerHealthType;
        private FieldInfo _healthField;
        private FieldInfo _maxHealthField;
        private FieldInfo _playerHealthCompField;

        private FieldInfo _moveSpeedField;
        private FieldInfo _sprintSpeedField;
        private FieldInfo _crouchSpeedField;
        private FieldInfo _jumpForceField;
        private FieldInfo _fallDamageTimerField;
        private FieldInfo _tumbleField;
        private float _origMoveSpeed = -1f;
        private float _origSprintSpeed = -1f;
        private float _origCrouchSpeed = -1f;
        private float _origJumpForce = -1f;

        private Type _physGrabberType;
        private FieldInfo _physGrabberInstField;
        private FieldInfo _grabRangeField;
        private FieldInfo _grabStrengthField;
        private FieldInfo _grabForceField;
        private float _origGrabRange = -1f;
        private float _origGrabStrength = -1f;

        private Type _cameraZoomType;
        private FieldInfo _camZoomInstField;
        private FieldInfo _zoomCurrentField;
        private FieldInfo _zoomDefaultField;
        private FieldInfo _zoomPrevField;
        private float _origZoomDefault = -1f;

        private Type _cameraShakeType;
        private FieldInfo _camShakeInstField;
        private FieldInfo _shakeStrengthField;

        private Type _envDirectorType;
        private FieldInfo _envInstField;
        private FieldInfo _fogStartField;
        private FieldInfo _fogEndField;
        private bool _origFogSaved = false;
        private bool _origFogEnabled = true;
        private float _origFogDensity = 0.05f;
        private float _origFogStart = 0f;
        private float _origFogEnd = 40f;

        private Light _fullbrightLight;
        private MethodInfo _grenadeTickStartMethod;
        private FieldInfo _inputDisableTimerField;
        private Type _cameraAimType;
        private FieldInfo _camAimDisableTimerField;

        // SharePermissions кэш
        private bool _shareReflectionInited = false;
        private PropertyInfo _localIdProp;
        private PropertyInfo _modsInstProp;
        private MethodInfo _addModMethod;
        private MethodInfo _authMethod;
        private PropertyInfo _capsCurProp;
        private PropertyInfo _capsToldProp;
        private object _allCapsVal;
        private Type _hostCapsType;

        private void Start()
        {
            _topBarRect = new Rect((Screen.width - 660f) * 0.5f, 18f, 660f, 34f);
            _activeListRect = new Rect(Screen.width - 235f, 18f, 215f, 100f);

            _bindConfigPath = Path.Combine(Paths.ConfigPath, "RepoMenuBinds.cfg");
            _mainConfigPath = Path.Combine(Paths.ConfigPath, "RepoMenuConfig.cfg");

            InitDefaultBinds();
            LoadBinds();
            LoadMainConfig();
            InitReflectionCache();
            RefreshSpawnPrefabsList();
            StartMediaWatcher();
        }

        private void OnDestroy()
        {
            RestoreRepoModalInput();
            SaveMainConfig();
            if (_fullbrightLight != null) UnityEngine.Object.Destroy(_fullbrightLight.gameObject);
            RestoreNoFogCamera();
            StopMediaWatcher();
        }

        private void MarkConfigDirty()
        {
            _configDirty = true;
            _configSaveTimer = 1.5f;
        }

        private void SaveMainConfig()
        {
            try
            {
                var ic = CultureInfo.InvariantCulture;
                var lines = new List<string>
                {
                    $"opacity={_menuOpacity.ToString(ic)}",
                    $"accent={_accentColorIndex}",
                    $"winter_theme={_winterTheme}",
                    $"god_mode={_godModeOn}",
                    $"inf_stamina={_infStaminaOn}",
                    $"speed_hack={_speedHackOn}",
                    $"speed_mult={_speedMultiplier.ToString(ic)}",
                    $"super_jump={_superJumpOn}",
                    $"jump_mult={_jumpMultiplier.ToString(ic)}",
                    $"no_fall={_noFallDamageOn}",
                    $"anti_ragdoll={_antiRagdollOn}",
                    $"inf_battery={_infBatteryOn}",
                    $"super_grab={_superGrabOn}",
                    $"grab_range={_grabRangeValue.ToString(ic)}",
                    $"custom_fov={_customFovOn}",
                    $"fov_val={_fovValue.ToString(ic)}",
                    $"no_fog={_noFogOn}",
                    $"fullbright={_fullbrightOn}",
                    $"no_shake={_noShakeOn}",
                    $"ortho_cam={_orthoCamOn}",
                    $"ortho_size={_orthoSize.ToString(ic)}",
                    $"unbreakable={_unbreakableLootOn}",
                    $"enemy_alert={_enemyAlertOn}",
                    $"ping_zero={_pingZeroOn}",
                    $"patch_share={_patchShareOn}",
                    $"hadset_bypass={_hadsetBypassOn}",
$"esp_players={_espPlayersOn}",
$"esp_enemies={_espEnemiesOn}",
$"esp_items={_espItemsOn}",
$"esp_extract={_espExtractionOn}",
$"esp_tracers={_espTracersOn}",
$"esp_toploot={_espTopLootOn}",
$"min_val={_minItemValueFilter.ToString(ic)}",
$"top_bar={_topBarRect.x.ToString(ic)}|{_topBarRect.y.ToString(ic)}",
$"col1={_col1Rect.x.ToString(ic)}|{_col1Rect.y.ToString(ic)}|{_col1Collapsed}",
$"col2={_col2Rect.x.ToString(ic)}|{_col2Rect.y.ToString(ic)}|{_col2Collapsed}",
$"col3={_col3Rect.x.ToString(ic)}|{_col3Rect.y.ToString(ic)}|{_col3Collapsed}",
$"col4={_col4Rect.x.ToString(ic)}|{_col4Rect.y.ToString(ic)}|{_col4Collapsed}",
$"active_hud={_activeListRect.x.ToString(ic)}|{_activeListRect.y.ToString(ic)}"
};
                lines.Add($"style_panel={_stylePanelRect.x.ToString(ic)}|{_stylePanelRect.y.ToString(ic)}|{_stylePanelCollapsed}");
                lines.Add("hud_hidden=" + string.Join(",", _repoHudHidden.ToArray()));
                File.WriteAllLines(_mainConfigPath, lines.ToArray());
                _configDirty = false;
            }
            catch { }
        }
        private void LoadMainConfig()
        {
            try
            {
                if (!File.Exists(_mainConfigPath)) return;
                foreach (var line in File.ReadAllLines(_mainConfigPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "style_panel": ParseWindowPos(val, ref _stylePanelRect, ref _stylePanelCollapsed); break;
                        case "hud_hidden":
                            _repoHudHidden.Clear();
                            foreach (string id in val.Split(','))
                                if (!string.IsNullOrWhiteSpace(id)) _repoHudHidden.Add(id.Trim());
                            break;
                        case "opacity": ReadConfigFloat(val, ref _menuOpacity); _menuOpacity = Mathf.Clamp(_menuOpacity, 0.45f, 1f); break;
                        case "winter_theme":
                            if (bool.TryParse(val, out bool winterTheme))
                                _winterTheme = winterTheme;
                            break;
                        case "accent": ReadConfigAccent(val); break;
                        case "god_mode": ReadConfigBool(val, ref _godModeOn); break;
                        case "inf_stamina": ReadConfigBool(val, ref _infStaminaOn); break;
                        case "speed_hack": ReadConfigBool(val, ref _speedHackOn); break;
                        case "speed_mult": ReadConfigFloat(val, ref _speedMultiplier); break;
                        case "super_jump": ReadConfigBool(val, ref _superJumpOn); break;
                        case "jump_mult": ReadConfigFloat(val, ref _jumpMultiplier); break;
                        case "no_fall": ReadConfigBool(val, ref _noFallDamageOn); break;
                        case "anti_ragdoll": ReadConfigBool(val, ref _antiRagdollOn); break;
                        case "inf_battery": ReadConfigBool(val, ref _infBatteryOn); break;
                        case "super_grab": ReadConfigBool(val, ref _superGrabOn); break;
                        case "grab_range": ReadConfigFloat(val, ref _grabRangeValue); break;
                        case "custom_fov": ReadConfigBool(val, ref _customFovOn); break;
                        case "fov_val": ReadConfigFloat(val, ref _fovValue); break;
                        case "no_fog": ReadConfigBool(val, ref _noFogOn); break;
                        case "fullbright": ReadConfigBool(val, ref _fullbrightOn); break;
                        case "no_shake": ReadConfigBool(val, ref _noShakeOn); break;
                        case "ortho_cam": ReadConfigBool(val, ref _orthoCamOn); break;
                        case "ortho_size": ReadConfigFloat(val, ref _orthoSize); break;
                        case "unbreakable": ReadConfigBool(val, ref _unbreakableLootOn); break;
                        case "enemy_alert": ReadConfigBool(val, ref _enemyAlertOn); break;
                        case "ping_zero": ReadConfigBool(val, ref _pingZeroOn); break;
                        case "patch_share": ReadConfigBool(val, ref _patchShareOn); break;
                        case "hadset_bypass": ReadConfigBool(val, ref _hadsetBypassOn); break;
                        case "esp_players": ReadConfigBool(val, ref _espPlayersOn); break;
                        case "esp_enemies": ReadConfigBool(val, ref _espEnemiesOn); break;
                        case "esp_items": ReadConfigBool(val, ref _espItemsOn); break;
                        case "esp_extract": ReadConfigBool(val, ref _espExtractionOn); break;
                        case "esp_tracers": ReadConfigBool(val, ref _espTracersOn); break;
                        case "esp_toploot": ReadConfigBool(val, ref _espTopLootOn); break;
                        case "min_val": ReadConfigFloat(val, ref _minItemValueFilter); break;
                        case "top_bar": ParseWindowPos(val, ref _topBarRect); break;
                        case "col1": ParseWindowPos(val, ref _col1Rect, ref _col1Collapsed); break;
                        case "col2": ParseWindowPos(val, ref _col2Rect, ref _col2Collapsed); break;
                        case "col3": ParseWindowPos(val, ref _col3Rect, ref _col3Collapsed); break;
                        case "col4": ParseWindowPos(val, ref _col4Rect, ref _col4Collapsed); break;
                        case "active_hud": ParseWindowPos(val, ref _activeListRect); break;
                    }
                }
            }
            catch { }
        }
        private static bool TryReadConfigFloat(string raw, out float value)
        {
            return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void ReadConfigFloat(string raw, ref float target)
        {
            if (TryReadConfigFloat(raw, out float value))
                target = value;
        }

        private static void ReadConfigBool(string raw, ref bool target)
        {
            if (bool.TryParse(raw, out bool value))
                target = value;
        }

        private void ReadConfigAccent(string raw)
        {
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                && value >= 0 && value < AccentColors.Length)
                _accentColorIndex = value;
        }

        private void ParseWindowPos(string raw, ref Rect targetRect, ref bool collapsed)
        {
            var tokens = raw.Split('|');
            if (tokens.Length < 2) return;

            if (TryReadConfigFloat(tokens[0], out float x))
                targetRect.x = Mathf.Clamp(x, 0f, Mathf.Max(0f, Screen.width - 100f));
            if (TryReadConfigFloat(tokens[1], out float y))
                targetRect.y = Mathf.Clamp(y, 0f, Mathf.Max(0f, Screen.height - 50f));
            if (tokens.Length >= 3)
                ReadConfigBool(tokens[2], ref collapsed);
        }

        private void ParseWindowPos(string raw, ref Rect targetRect)
        {
            bool unused = false;
            ParseWindowPos(raw, ref targetRect, ref unused);
        }

        private void PushToast(string title, string subtitle, bool positive = true)
        {
            _statusMessage = $"{title}: {subtitle}";
            _toasts.Add(new ToastItem
            {
                Title = title,
                Subtitle = subtitle,
                Timer = 3.0f,
                MaxTime = 3.0f,
                IsPositive = positive
            });
            if (_toasts.Count > 5)
                _toasts.RemoveAt(0);
        }
        private void InitDefaultBinds()
        {
            _binds["ping_zero"] = KeyCode.F8;
            _binds["noclip"] = KeyCode.F9;
            _binds["hadset_sit"] = KeyCode.F5;
            _binds["grenade_boom"] = KeyCode.F6;
            _binds["tp_lobby"] = KeyCode.F7;
        }

        private void SaveBinds()
        {
            try
            {
                var lines = new List<string>();
                foreach (var kv in _binds)
                    lines.Add($"{kv.Key}={kv.Value}");
                File.WriteAllLines(_bindConfigPath, lines.ToArray());
            }
            catch { }
        }

        private void LoadBinds()
        {
            try
            {
                if (!File.Exists(_bindConfigPath)) return;
                foreach (var line in File.ReadAllLines(_bindConfigPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (Enum.TryParse(v, out KeyCode kc))
                        _binds[k] = kc;
                }
            }
            catch { }
        }

        private KeyCode GetBind(string id) => _binds.TryGetValue(id, out var kc) ? kc : KeyCode.None;

        private string GetBindLabel(string id)
        {
            if (_bindingTargetId == id) return "...";
            KeyCode kc = GetBind(id);
            return kc == KeyCode.None ? "" : kc.ToString();
        }

        private void ExecuteActionById(string id)
        {
            switch (id)
            {
                case "media_prev": SendMediaKey(VK_MEDIA_PREV_TRACK); break;
                case "media_play": SendMediaKey(VK_MEDIA_PLAY_PAUSE); break;
                case "media_next": SendMediaKey(VK_MEDIA_NEXT_TRACK); break;
                case "media_vol_down": SendMediaKey(VK_VOLUME_DOWN); break;
                case "media_mute": SendMediaKey(VK_VOLUME_MUTE); break;
                case "media_vol_up": SendMediaKey(VK_VOLUME_UP); break;
                // Разовые действия
                case "tp_items": RunTeleportAllItems(); break;
                case "spawn_item": RunSpawnSelectedItem(); break;
                case "add_money": RunAddMoney(10000); break;
                case "tp_lobby": RunTPLobby(); break;
                case "hadset_sit": RunHadsetSit(); break;
                case "grenade_boom": RunGrenadeBoom(); break;

                // Переключатели (с вызовом сеттеров, где они есть)
                case "ping_zero": SetPingZero(!_pingZeroOn); break;
                case "noclip": SetNoclip(!_noclipOn); break;
                case "speed_hack": SetSpeedHack(!_speedHackOn); break;
                case "super_jump": SetSuperJump(!_superJumpOn); break;
                case "super_grab": SetSuperGrab(!_superGrabOn); break;
                case "custom_fov": SetCustomFov(!_customFovOn); break;
                case "no_fog": SetNoFog(!_noFogOn); break;
                case "ortho_cam": SetOrthoCam(!_orthoCamOn); break;
                case "fullbright": SetFullbright(!_fullbrightOn); break;
                case "unbreakable": SetUnbreakableLoot(!_unbreakableLootOn); break;
                case "freeze_enemies": SetFreezeEnemies(!_freezeEnemiesOn); break;

                // Простые булевы флаги
                case "god_mode": _godModeOn = !_godModeOn; MarkConfigDirty(); break;
                case "inf_stamina": _infStaminaOn = !_infStaminaOn; MarkConfigDirty(); break;
                case "inf_battery": _infBatteryOn = !_infBatteryOn; MarkConfigDirty(); break;
                case "anti_ragdoll": _antiRagdollOn = !_antiRagdollOn; MarkConfigDirty(); break;
                case "no_fall": _noFallDamageOn = !_noFallDamageOn; MarkConfigDirty(); break;
                case "no_shake": _noShakeOn = !_noShakeOn; MarkConfigDirty(); break;
                case "patch_share": _patchShareOn = !_patchShareOn; MarkConfigDirty(); break;
                case "hadset_bypass": _hadsetBypassOn = !_hadsetBypassOn; MarkConfigDirty(); break;

                // ESP и радар
                case "esp_players": _espPlayersOn = !_espPlayersOn; MarkConfigDirty(); break;
                case "esp_enemies": _espEnemiesOn = !_espEnemiesOn; RefreshSceneCache(); MarkConfigDirty(); break;
                case "esp_items": _espItemsOn = !_espItemsOn; RefreshSceneCache(); MarkConfigDirty(); break;
                case "esp_extract": _espExtractionOn = !_espExtractionOn; RefreshSceneCache(); MarkConfigDirty(); break;
                case "esp_tracers": _espTracersOn = !_espTracersOn; MarkConfigDirty(); break;
                case "esp_toploot": _espTopLootOn = !_espTopLootOn; MarkConfigDirty(); break;
                case "enemy_alert": _enemyAlertOn = !_enemyAlertOn; MarkConfigDirty(); break;
            }
        }


        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Insert))
            {
                _isOpen = !_isOpen;
                if (!_isOpen) _bindingTargetId = null;
            }
            UpdateRepoModalInput();
            if (_isOpen) BlockGameInput();
            if (_splashStarted && !_splashFinished)
            {
                _splashTimer -= Time.unscaledDeltaTime;
                if (_splashTimer <= 0f || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
                {
                    _splashFinished = true;
                    _splashTimer = 0f;
                }
            }

            float targetAlpha = _isOpen ? 1f : 0f;

            if (_configDirty)
            {
                _configSaveTimer -= Time.unscaledDeltaTime;
                if (_configSaveTimer <= 0f)
                    SaveMainConfig();
            }
            _fpsFrames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer >= 0.5f)
            {
                _currentFps = Mathf.RoundToInt(_fpsFrames / _fpsTimer);
                _fpsFrames = 0;
                _fpsTimer = 0f;
            }
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                _toasts.ElementAt(i).Timer -= Time.unscaledDeltaTime;
                if (_toasts.ElementAt(i).Timer <= 0f)
                    _toasts.RemoveAt(i);
            }
            if (_bindingTargetId != null)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace))
                {
                    _binds[_bindingTargetId] = KeyCode.None;
                    SaveBinds();
                    PushToast("Бинд очищен", _bindingTargetId, false);
                    _bindingTargetId = null;
                    return;
                }
                foreach (KeyCode kc in Enum.GetValues(typeof(KeyCode)))
                {
                    if (kc == KeyCode.None || kc == KeyCode.Mouse0 || kc == KeyCode.Mouse1 || kc == KeyCode.Mouse2 || kc == KeyCode.Insert)
                        continue;
                    if (Input.GetKeyDown(kc))
                    {
                        _binds[_bindingTargetId] = kc;
                        SaveBinds();
                        PushToast("Назначен бинд", $"Клавиша: {kc}", true);
                        _bindingTargetId = null;
                        return;
                    }
                }
                return;
            }
            foreach (var kv in _binds)
            {
                if (kv.Value != KeyCode.None && Input.GetKeyDown(kv.Value))
                {
                    ExecuteActionById(kv.Key);
                }
            }
            if (_hadsetBypassOn) UpdateHadsetBypass();
            if (_patchShareOn) UpdatePatchShare();
            if (_pingZeroOn) UpdatePingZero();
            if (_infStaminaOn) UpdateInfiniteStamina();
            if (_noclipOn && !_isOpen) UpdateNoclip();
            if (_godModeOn) UpdateGodMode();
            if (_speedHackOn) UpdateSpeedHack();
            if (_superJumpOn) UpdateSuperJump();
            if (_noFallDamageOn) UpdateNoFallDamage();
            if (_antiRagdollOn) UpdateAntiRagdoll();
            if (_infBatteryOn) UpdateInfiniteBattery();
            if (_superGrabOn) UpdateSuperGrab();
            if (_freezeEnemiesOn) UpdateFreezeEnemies();
            if (_unbreakableLootOn) UpdateUnbreakableLoot();
            if (_fullbrightOn) UpdateFullbright();
            if (_customFovOn) UpdateCustomFov();
            if (_orthoCamOn) UpdateOrthoCam();
            if (_noShakeOn) UpdateNoShake();
            _cacheTimer += Time.unscaledDeltaTime;
            if (_cacheTimer >= 0.8f)
            {
                _cacheTimer = 0f;
                RefreshSceneCache();
            }
        }
        private readonly HashSet<Behaviour> _repoPausedSystems = new HashSet<Behaviour>();
        private bool _repoModalActive;
        private bool _repoCursorWasVisible;
        private CursorLockMode _repoCursorWasLocked;
        private float _repoNextModalScan;
        private int _repoLastOpenFrame;
        private Type _repoEventSystemType;

        private void UpdateRepoModalInput()
        {
            if (!_isOpen)
            {
                if (!_repoModalActive) return;

                // Do not dispatch the release of the menu's close click to the game.
                if (Time.frameCount <= _repoLastOpenFrame + 1) return;
                for (int i = 0; i < 3; i++)
                    if (Input.GetMouseButton(i) || Input.GetMouseButtonUp(i)) return;

                RestoreRepoModalInput();
                return;
            }

            _repoLastOpenFrame = Time.frameCount;
            if (!_repoModalActive)
            {
                _repoCursorWasVisible = Cursor.visible;
                _repoCursorWasLocked = Cursor.lockState;
                _repoModalActive = true;
                _repoNextModalScan = 0f;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (Time.unscaledTime < _repoNextModalScan) return;
            _repoNextModalScan = Time.unscaledTime + 0.2f;

            if (_repoEventSystemType == null)
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    _repoEventSystemType = asm.GetType("UnityEngine.EventSystems.EventSystem");
                    if (_repoEventSystemType != null) break;
                }
            }

            PauseRepoInputBehaviours(_repoEventSystemType);
            PauseRepoInputBehaviours(_cameraAimType);
        }

        private void PauseRepoInputBehaviours(Type type)
        {
            if (type == null || !typeof(Behaviour).IsAssignableFrom(type)) return;
            foreach (var obj in UnityEngine.Object.FindObjectsByType(type, FindObjectsSortMode.None))
            {
                var behaviour = obj as Behaviour;
                if (behaviour == null || !behaviour.enabled) continue;
                _repoPausedSystems.Add(behaviour);
                behaviour.enabled = false;
            }
        }

        private void RestoreRepoModalInput()
        {
            if (!_repoModalActive) return;
            _repoModalActive = false;
            foreach (var behaviour in _repoPausedSystems)
                if (behaviour != null) behaviour.enabled = true;
            _repoPausedSystems.Clear();
            Cursor.lockState = _repoCursorWasLocked;
            Cursor.visible = _repoCursorWasVisible;
        }

        private void BlockGameInput()
        {
            var pc = PlayerController.instance;
            if (pc != null && _inputDisableTimerField != null)
            {
                _inputDisableTimerField.SetValue(pc, 0.1f);
            }
            if (_cameraAimType != null && _camAimDisableTimerField != null)
            {
                var camAim = UnityEngine.Object.FindFirstObjectByType(_cameraAimType);
                if (camAim != null)
                    _camAimDisableTimerField.SetValue(camAim, 0.1f);
            }
        }
        private void LateUpdate()
        {
            if (_customFovOn) UpdateCustomFov();
            if (_superGrabOn) UpdateSuperGrab();
            if (_noFogOn) UpdateNoFog();
            if (_noShakeOn) UpdateNoShake();
            if (!_isOpen) return;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
        private void RefreshSceneCache()
        {
            if (_pingZeroOn)
            {
                _cachedAvatars = UnityEngine.Object.FindObjectsByType(typeof(PlayerAvatar), FindObjectsSortMode.None) as PlayerAvatar[];
            }
            _cachedEnemies.Clear();
            ResetEnemyBodyCache();
            _nearestEnemyDist = 999f;
            Transform meTr = PlayerController.instance != null ? PlayerController.instance.transform : Camera.main?.transform;
            if ((_espEnemiesOn || _freezeEnemiesOn || _enemyAlertOn) && _enemyType != null)
            {
                var foundEnemies = UnityEngine.Object.FindObjectsByType(_enemyType, FindObjectsSortMode.None);
                if (foundEnemies != null)
                {
                    foreach (var obj in foundEnemies)
                    {
                        var comp = obj as Component;
                        if (comp != null && comp.gameObject.activeInHierarchy)
                        {
                            _cachedEnemies.Add(comp);
                            if (meTr != null)
                            {
                                float d = Vector3.Distance(meTr.position, comp.transform.position);
                                if (d < _nearestEnemyDist) _nearestEnemyDist = d;
                            }
                        }
                    }
                }
            }
            _cachedItems.Clear();
            _topLootIds.Clear();
            if ((_espItemsOn || _unbreakableLootOn) && _valuableType != null)
            {
                var foundItems = UnityEngine.Object.FindObjectsByType(_valuableType, FindObjectsSortMode.None);
                var scored = new List<KeyValuePair<int, float>>();
                if (foundItems != null)
                {
                    foreach (var obj in foundItems)
                    {
                        var comp = obj as Component;
                        if (comp != null && comp.gameObject.activeInHierarchy)
                        {
                            _cachedItems.Add(comp);
                            float val = GetItemDollarValue(comp);
                            scored.Add(new KeyValuePair<int, float>(comp.GetInstanceID(), val));
                        }
                    }
                }
                foreach (var top in scored.OrderByDescending(kv => kv.Value).Take(3))
                {
                    if (top.Value > 0f)
                        _topLootIds.Add(top.Key);
                }
            }
            _cachedExtractions.Clear();
            if (_espExtractionOn && _extractionType != null)
            {
                var foundEx = UnityEngine.Object.FindObjectsByType(_extractionType, FindObjectsSortMode.None);
                if (foundEx != null)
                {
                    foreach (var obj in foundEx)
                    {
                        var comp = obj as Component;
                        if (comp != null && comp.gameObject.activeInHierarchy)
                            _cachedExtractions.Add(comp);
                    }
                }
            }
            if (_spawnPrefabs.Count == 0)
            {
                RefreshSpawnPrefabsList();
            }
        }
        private float GetItemDollarValue(Component item)
        {
            if (item == null || _valuableDollarField == null) return 0f;
            object v = _valuableDollarField.GetValue(item);
            if (v is float f) return f;
            if (v is int i) return i;
            return 0f;
        }
        private void InitReflectionCache()
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (_carryFriendType == null) _carryFriendType = asm.GetType("Zishan.CarryFriend.CarryFriendBehaviour");
                if (_enemyType == null) _enemyType = asm.GetType("EnemyParent") ?? asm.GetType("Enemy");
                if (_valuableType == null) _valuableType = asm.GetType("ValuableObject");
                if (_extractionType == null) _extractionType = asm.GetType("ExtractionPoint");
                if (_itemBatteryType == null) _itemBatteryType = asm.GetType("ItemBattery");
                if (_playerHealthType == null) _playerHealthType = asm.GetType("PlayerHealth");
                if (_physGrabberType == null) _physGrabberType = asm.GetType("PhysGrabber");
                if (_cameraAimType == null) _cameraAimType = asm.GetType("CameraAim");
                if (_cameraZoomType == null) _cameraZoomType = asm.GetType("CameraZoom");
                if (_cameraShakeType == null) _cameraShakeType = asm.GetType("CameraShake");
                if (_envDirectorType == null) _envDirectorType = asm.GetType("EnvironmentDirector");
            }
            if (_carryFriendType != null)
            {
                _handleCarryMethod = _carryFriendType.GetMethod("HandleCarryAction", flags);
                _sendEventMethod = _carryFriendType.GetMethod("SendCarryEvent", flags);
                _hostInstalledField = _carryFriendType.GetField("_isHostModInstalled", flags);
                _hostPromptField = _carryFriendType.GetField("_hostNoticeDialogPromptTimer", flags);
            }
            if (_valuableType != null)
            {
                _valuableDollarField = _valuableType.GetField("dollarValueCurrent", flags) ?? _valuableType.GetField("dollarValueOriginal", flags);
                _valuableDollarOrigField = _valuableType.GetField("dollarValueOriginal", flags);
            }
            if (_itemBatteryType != null)
            {
                _batteryLifeField = _itemBatteryType.GetField("batteryLife", flags) ?? _itemBatteryType.GetField("batteryLifeInt", flags);
            }
            var avatarType = typeof(PlayerAvatar);
            _voicePingField = avatarType.GetField("clientVoicePing", flags);
            _playerPingField = avatarType.GetField("playerPing", flags);
            _pingTimerField = avatarType.GetField("playerPingTimer", flags);
            _isLocalField = avatarType.GetField("isLocal", flags);
            _playerNameField = avatarType.GetField("playerName", flags);
            _clientPosField = avatarType.GetField("clientPosition", flags);
            _clientPosCurField = avatarType.GetField("clientPositionCurrent", flags);
            _playerHealthCompField = avatarType.GetField("playerHealth", flags);
            _tumbleField = avatarType.GetField("tumble", flags);
            if (_playerHealthType != null)
            {
                _healthField = _playerHealthType.GetField("health", flags) ?? _playerHealthType.GetField("currentHealth", flags);
                _maxHealthField = _playerHealthType.GetField("maxHealth", flags);
            }
            var ctrlType = typeof(PlayerController);
            _energyCurrentField = ctrlType.GetField("EnergyCurrent", flags);
            _energyStartField = ctrlType.GetField("EnergyStart", flags);
            _sprintDrainField = ctrlType.GetField("EnergySprintDrain", flags);
            _moveSpeedField = ctrlType.GetField("MoveSpeed", flags);
            _sprintSpeedField = ctrlType.GetField("SprintSpeed", flags);
            _crouchSpeedField = ctrlType.GetField("CrouchSpeed", flags);
            _jumpForceField = ctrlType.GetField("JumpForce", flags);
            _fallDamageTimerField = ctrlType.GetField("fallDamageResetTimer", flags) ?? ctrlType.GetField("FallDamageResetTimer", flags);
            _inputDisableTimerField = ctrlType.GetField("InputDisableTimer", flags);
            if (_cameraAimType != null)
            {
                _camAimDisableTimerField = _cameraAimType.GetField("AimDisableTimer", flags) ?? _cameraAimType.GetField("aimDisableTimer", flags);
            }
            if (_cameraZoomType != null)
            {
                _camZoomInstField = _cameraZoomType.GetField("instance", flags) ?? _cameraZoomType.GetField("Instance", flags);
                _zoomCurrentField = _cameraZoomType.GetField("zoomCurrent", flags) ?? _cameraZoomType.GetField("currentZoom", flags);
                _zoomDefaultField = _cameraZoomType.GetField("zoomDefault", flags) ?? _cameraZoomType.GetField("defaultZoom", flags);
                _zoomPrevField = _cameraZoomType.GetField("zoomPrev", flags);
            }
            if (_cameraShakeType != null)
            {
                _camShakeInstField = _cameraShakeType.GetField("instance", flags) ?? _cameraShakeType.GetField("Instance", flags);
                _shakeStrengthField = _cameraShakeType.GetField("strength", flags) ?? _cameraShakeType.GetField("shakeStrength", flags);
            }
            if (_envDirectorType != null)
            {
                _envInstField = _envDirectorType.GetField("instance", flags) ?? _envDirectorType.GetField("Instance", flags);
                _fogStartField = _envDirectorType.GetField("fogStartDistance", flags) ?? _envDirectorType.GetField("fogStart", flags);
                _fogEndField = _envDirectorType.GetField("fogEndDistance", flags) ?? _envDirectorType.GetField("fogEnd", flags);
            }
            if (_physGrabberType != null)
            {
                _physGrabberInstField = _physGrabberType.GetField("instance", flags) ?? _physGrabberType.GetField("Instance", flags);
                _grabRangeField = _physGrabberType.GetField("grabRange", flags);
                _grabStrengthField = _physGrabberType.GetField("grabStrength", flags);
                _grabForceField = _physGrabberType.GetField("grabForce", flags);
            }
            _grenadeTickStartMethod = typeof(ItemGrenade).GetMethod("TickStart", flags);
        }
    }
}