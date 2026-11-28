using Photon.Pun;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace RepoMenu
{
    public partial class MenuController
    {
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const byte VK_VOLUME_MUTE = 0xAD;
        private const byte VK_VOLUME_DOWN = 0xAE;
        private const byte VK_VOLUME_UP = 0xAF;
        private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        private const byte VK_MEDIA_PREV_TRACK = 0xB1;
        private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        private static void SendMediaKey(byte keyCode)
        {
            keybd_event(keyCode, 0, 0, UIntPtr.Zero);
            keybd_event(keyCode, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        private Rect _topBarRect;
        private Rect _activeListRect;
        private Rect _col1Rect = new Rect(25, 75, 245, 275);
        private Rect _col2Rect = new Rect(285, 75, 255, 515);
        private Rect _col3Rect = new Rect(555, 75, 255, 515);
        private Rect _col4Rect = new Rect(825, 75, 255, 385);

        private bool _col1Collapsed = false;
        private bool _col2Collapsed = false;
        private bool _col3Collapsed = false;
        private bool _col4Collapsed = false;

        // Вкладки внутри карточек (0 = Основные, 1 = Доп. / Визуал)
        private int _col2Tab = 0;
        private int _col3Tab = 0;

        private bool _stylesInited = false;
        private Texture2D _texBackdrop;
        private Texture2D _texBgCard;
        private Texture2D _texBgHeader;
        private Texture2D _texBorder;
        private Texture2D _texHover;
        private Texture2D _texActiveRow;
        private Texture2D _texBtnBg;
        private Texture2D _texCursor;
        private Texture2D _texEspPlayer;
        private Texture2D _texEspEnemy;
        private Texture2D _texEspItem;
        private Texture2D _texEspTopLoot;
        private Texture2D _texEspExtract;
        private Texture2D _texCoverAccent;
        private Texture2D _texToastOff;
        private Texture2D _texSliderTrack;
        private Texture2D _texAlertBg;

        private GUIStyle _styleCardTitle;
        private GUIStyle _styleSectionLabel;
        private GUIStyle _styleItemText;
        private GUIStyle _styleItemActive;
        private GUIStyle _styleBindTag;
        private GUIStyle _styleCheckmark;
        private GUIStyle _styleHeaderBtn;
        private GUIStyle _styleBrand;
        private GUIStyle _styleMetrics;
        private GUIStyle _styleStatus;
        private GUIStyle _styleTrackName;
        private GUIStyle _styleTrackSub;
        private GUIStyle _styleCursor;
        private GUIStyle _styleEspLabel;
        private GUIStyle _styleMediaBtn;
        private GUIStyle _styleActiveHudItem;
        private GUIStyle _styleSliderVal;
        private GUIStyle _styleAlertText;

        // Данные трека и обложка
        private volatile string _nowPlayingTitle = "Ожидание трека...";
        private volatile string _nowPlayingArtist = "";
        private volatile byte[] _pendingCoverBytes = null;
        private volatile bool _clearCoverFlag = false;
        private Texture2D _coverTexture = null;
        private MethodInfo _loadImageMethod;

        private Process _mediaPsProcess;
        private Thread _mediaReaderThread;
        private volatile bool _mediaWatcherRunning = false;

        private static readonly Color[] AccentColors = new Color[]
        {
            new Color(0.18f, 0.52f, 0.98f, 1f),
            new Color(0.20f, 0.85f, 0.48f, 1f),
            new Color(0.95f, 0.30f, 0.38f, 1f),
            new Color(0.65f, 0.35f, 0.96f, 1f),
            new Color(0.96f, 0.65f, 0.18f, 1f)
        };

        private static readonly string[] AccentNames = new string[]
        {
            "Синий", "Зелёный", "Красный", "Фиолет", "Янтарь"
        };

        private void RebuildDynamicTextures()
        {
            if (_texBgCard != null) UnityEngine.Object.Destroy(_texBgCard);
            if (_texCoverAccent != null) UnityEngine.Object.Destroy(_texCoverAccent);

            _texBgCard = MakeTex(new Color(0.08f, 0.085f, 0.09f, _menuOpacity));
            Color ac = AccentColors.ElementAtOrDefault(_accentColorIndex);
            if (ac.a <= 0f) ac = AccentColors.First();
            _texCoverAccent = MakeTex(ac);

            if (_styleMetrics != null) _styleMetrics.normal.textColor = ac;
            if (_styleSliderVal != null) _styleSliderVal.normal.textColor = ac;
        }

        private void StartMediaWatcher()
        {
            if (_mediaWatcherRunning) return;
            _mediaWatcherRunning = true;

            _mediaReaderThread = new Thread(() =>
            {
                try
                {
                    string psScript =
                        "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " +
                        "Add-Type -AssemblyName System.Runtime.WindowsRuntime; " +
                        "$null = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime]; " +
                        "$null = [Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime]; " +
                        "$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters().ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1); " +
                        "function Await($op, $type) { $asTaskGeneric.MakeGenericMethod($type).Invoke($null, @($op)).GetAwaiter().GetResult() }; " +
                        "$lastTitle = ''; $hasCover = $false; " +
                        "while ($true) { " +
                        "  try { " +
                        "    $mgr = Await ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]); " +
                        "    $session = $mgr.GetCurrentSession(); " +
                        "    if ($session) { " +
                        "      $props = Await ($session.TryGetMediaPropertiesAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties]); " +
                        "      $t = $props.Title; $a = $props.Artist; " +
                        "      if ($t) { " +
                        "        if ($t -ne $lastTitle) { $lastTitle = $t; $hasCover = $false; } " +
                        "        if (-not $hasCover) { " +
                        "          $b64 = ''; " +
                        "          if ($props.Thumbnail) { " +
                        "            try { " +
                        "              $stream = Await ($props.Thumbnail.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType]); " +
                        "              $size = [uint32]$stream.Size; " +
                        "              if ($size -gt 0 -and $size -lt 2097152) { " +
                        "                $reader = New-Object Windows.Storage.Streams.DataReader($stream.GetInputStreamAt(0)); " +
                        "                $null = Await ($reader.LoadAsync($size)) ([uint32]); " +
                        "                $bytes = New-Object byte[] $size; " +
                        "                $reader.ReadBytes($bytes); " +
                        "                $b64 = [Convert]::ToBase64String($bytes); " +
                        "                $hasCover = $true; " +
                        "              } " +
                        "            } catch {} " +
                        "          } " +
                        "          Write-Output ('TRACK|' + ($t -replace '\\|',' ') + '|' + ($a -replace '\\|',' ') + '|' + $b64); " +
                        "        } " +
                        "      } else { $lastTitle = ''; $hasCover = $false; Write-Output 'NONE'; } " +
                        "    } else { $lastTitle = ''; $hasCover = $false; Write-Output 'NONE'; } " +
                        "  } catch { $lastTitle = ''; $hasCover = $false; Write-Output 'NONE'; } " +
                        "  Start-Sleep -Seconds 2; " +
                        "}";

                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"{psScript}\"",
                        RedirectStandardOutput = true,
                        StandardOutputEncoding = System.Text.Encoding.UTF8,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };

                    _mediaPsProcess = Process.Start(psi);
                    while (_mediaWatcherRunning && _mediaPsProcess != null && !_mediaPsProcess.HasExited)
                    {
                        string line = _mediaPsProcess.StandardOutput.ReadLine();
                        if (string.IsNullOrWhiteSpace(line)) continue;

                        if (line == "NONE")
                        {
                            _nowPlayingTitle = "Ничего не играет";
                            _nowPlayingArtist = "";
                            _clearCoverFlag = true;
                        }
                        else if (line.StartsWith("TRACK|"))
                        {
                            var parts = line.Split(new[] { '|' }, 4);
                            if (parts.Length >= 3)
                            {
                                string p1 = parts.Skip(1).FirstOrDefault() ?? "";
                                string p2 = parts.Skip(2).FirstOrDefault() ?? "";
                                string p3 = parts.Skip(3).FirstOrDefault() ?? "";
                                _nowPlayingTitle = string.IsNullOrWhiteSpace(p1) ? "Без названия" : p1.Trim();
                                _nowPlayingArtist = p2.Trim();
                                if (!string.IsNullOrWhiteSpace(p3))
                                {
                                    try
                                    {
                                        _pendingCoverBytes = Convert.FromBase64String(p3.Trim());
                                    }
                                    catch
                                    {
                                        _clearCoverFlag = true;
                                    }
                                }
                                else
                                {
                                    _clearCoverFlag = true;
                                }
                            }
                        }
                    }
                }
                catch
                {
                    _nowPlayingTitle = "Медиа-управление активно";
                }
            });
            _mediaReaderThread.IsBackground = true;
            _mediaReaderThread.Start();
        }
        private void StopMediaWatcher()
        {
            _mediaWatcherRunning = false;
            try
            {
                if (_mediaPsProcess != null && !_mediaPsProcess.HasExited)
                    _mediaPsProcess.Kill();
            }
            catch { }
        }
        private void UpdateCoverTexture()
        {
            if (_clearCoverFlag)
            {
                _clearCoverFlag = false;
                if (_coverTexture != null)
                {
                    UnityEngine.Object.Destroy(_coverTexture);
                    _coverTexture = null;
                }
            }
            byte[] data = _pendingCoverBytes;
            if (data != null)
            {
                _pendingCoverBytes = null;
                try
                {
                    if (_loadImageMethod == null)
                    {
                        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                        {
                            var imgConvType = asm.GetType("UnityEngine.ImageConversion");
                            if (imgConvType != null)
                            {
                                _loadImageMethod = imgConvType.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                                if (_loadImageMethod != null) break;
                            }
                        }
                    }
                    if (_loadImageMethod != null)
                    {
                        if (_coverTexture == null)
                        {
                            _coverTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                            _coverTexture.hideFlags = HideFlags.HideAndDontSave;
                        }
                        _loadImageMethod.Invoke(null, new object[] { _coverTexture, data });
                    }
                }
                catch { }
            }
        }
        private Texture2D MakeTex(Color col)
        {
            var tex = new Texture2D(1, 1);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixel(0, 0, col);
            tex.Apply();
            return tex;
        }
        private void InitStyles()
        {
            if (_stylesInited && _texBgCard != null) return;
            _texBackdrop = MakeTex(new Color(0.02f, 0.02f, 0.03f, 0.58f));
            _texBgHeader = MakeTex(new Color(0.11f, 0.115f, 0.12f, 0.98f));
            _texBorder = MakeTex(new Color(0.22f, 0.23f, 0.25f, 1f));
            _texHover = MakeTex(new Color(0.17f, 0.17f, 0.19f, 1f));
            _texActiveRow = MakeTex(new Color(0.14f, 0.145f, 0.16f, 1f));
            _texBtnBg = MakeTex(new Color(0.12f, 0.12f, 0.14f, 1f));
            _texCursor = MakeTex(new Color(0.96f, 0.96f, 1f, 1f));
            _texToastOff = MakeTex(new Color(0.85f, 0.28f, 0.30f, 1f));
            _texSliderTrack = MakeTex(new Color(0.15f, 0.16f, 0.18f, 1f));
            _texAlertBg = MakeTex(new Color(0.55f, 0.08f, 0.10f, 0.85f));
            _texEspPlayer = MakeTex(new Color(0.25f, 0.95f, 0.45f, 0.85f));
            _texEspEnemy = MakeTex(new Color(0.95f, 0.25f, 0.25f, 0.90f));
            _texEspItem = MakeTex(new Color(0.98f, 0.82f, 0.20f, 0.85f));
            _texEspTopLoot = MakeTex(new Color(0.15f, 0.92f, 0.98f, 0.95f));
            _texEspExtract = MakeTex(new Color(0.75f, 0.35f, 0.98f, 0.92f));
            _styleBrand = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _styleBrand.normal.textColor = new Color(0.95f, 0.96f, 0.97f);
            _styleMetrics = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _styleCardTitle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _styleCardTitle.normal.textColor = new Color(0.91f, 0.92f, 0.94f);
            _styleSectionLabel = new GUIStyle(GUI.skin.label) { fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _styleSectionLabel.normal.textColor = new Color(0.45f, 0.46f, 0.49f);
            _styleItemText = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
            _styleItemText.normal.textColor = new Color(0.76f, 0.76f, 0.79f);
            _styleItemActive = new GUIStyle(_styleItemText);
            _styleItemActive.normal.textColor = new Color(0.98f, 0.98f, 1f);
            _styleSliderVal = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            _styleBindTag = new GUIStyle(GUI.skin.label) { fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            _styleBindTag.normal.textColor = new Color(0.55f, 0.65f, 0.85f);
            _styleCheckmark = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            _styleCheckmark.normal.textColor = new Color(0.95f, 0.95f, 0.98f);
            _styleHeaderBtn = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _styleHeaderBtn.normal.textColor = new Color(0.65f, 0.65f, 0.68f);
            _styleMediaBtn = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _styleMediaBtn.normal.textColor = new Color(0.92f, 0.92f, 0.95f);
            _styleTrackName = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip };
            _styleTrackName.normal.textColor = new Color(0.95f, 0.95f, 0.98f);
            _styleTrackSub = new GUIStyle(GUI.skin.label) { fontSize = 10, alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip };
            _styleTrackSub.normal.textColor = new Color(0.62f, 0.64f, 0.68f);
            _styleStatus = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleRight };
            _styleStatus.normal.textColor = new Color(0.58f, 0.60f, 0.64f);
            _styleCursor = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
            _styleCursor.normal.textColor = Color.white;
            _styleEspLabel = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _styleEspLabel.normal.textColor = Color.white;
            _styleActiveHudItem = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            _styleActiveHudItem.normal.textColor = new Color(0.92f, 0.94f, 0.98f);
            _styleAlertText = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _styleAlertText.normal.textColor = new Color(1f, 0.88f, 0.88f);
            RebuildDynamicTextures();
            _stylesInited = true;
        }
        private List<string> GetActiveFeatureNames()
        {
            var list = new List<string>();

            if (_godModeOn) list.Add("Бессмертие");
            if (_infStaminaOn) list.Add("Беск. стамина");
            if (_infBatteryOn) list.Add("Беск. батарея");
            if (_antiRagdollOn) list.Add("Anti-Ragdoll");
            if (_noFallDamageOn) list.Add("Без урона падения");
            if (_speedHackOn) list.Add($"Бег ({_speedMultiplier:F1}x)");
            if (_superJumpOn) list.Add($"Прыжок ({_jumpMultiplier:F1}x)");
            if (_superGrabOn) list.Add($"Захват ({_grabRangeValue:F0}м)");
            if (_customFovOn) list.Add($"FOV ({_fovValue:F0}°)");
            if (_orthoCamOn) list.Add($"Орто-камера ({_orthoSize:F1})");
            if (_unbreakableLootOn) list.Add("Неразбиваемый лут");
            if (_noFogOn) list.Add("Без тумана");
            if (_fullbrightOn) list.Add("Fullbright");
            if (_noShakeOn) list.Add("Без тряски камеры");
            if (_noclipOn) list.Add("Полёт / Noclip");
            if (_pingZeroOn) list.Add("Нулевой пинг");
            if (_patchShareOn) list.Add("SharePermissions");
            if (_hadsetBypassOn) list.Add("Hadset Bypass");
            if (_freezeEnemiesOn) list.Add("Заморозка монстров");
            if (_espPlayersOn) list.Add("ESP: Игроки");
            if (_espEnemiesOn) list.Add("ESP: Враги");
            if (_espItemsOn) list.Add("ESP: Предметы");
            if (_espExtractionOn) list.Add("ESP: Точки сдачи");
            return list;
        }
        private void OnGUI()
        {
            InitStyles();
            UpdateCoverTexture();
            // 1. ESP (нижний слой)
            if (_espPlayersOn || _espEnemiesOn || _espItemsOn || _espExtractionOn)
                DrawEspOverlay();
            // 2. Предупреждение о монстрах рядом (< 12м)
            if (_enemyAlertOn && _nearestEnemyDist < 12f)
            {
                Rect alertRect = new Rect((Screen.width - 280f) * 0.5f, 64f, 280f, 28f);
                GUI.DrawTexture(alertRect, _texEspEnemy);
                GUI.DrawTexture(new Rect(alertRect.x + 1, alertRect.y + 1, alertRect.width - 2, alertRect.height - 2), _texAlertBg);
                GUI.Label(alertRect, $"⚠ МОНСТР РЯДОМ: {_nearestEnemyDist:F1} м ⚠", _styleAlertText);
            }
            // 3. Окно активных функций
            var activeList = GetActiveFeatureNames();
            if (activeList.Count > 0)
            {
                float hudHeight = 28f + activeList.Count * 20f;
                _activeListRect.height = hudHeight;
                if (_isOpen)
                {
                    Rect prevActive = _activeListRect;
                    _activeListRect = GUI.Window(9906, _activeListRect, (id) => DrawActiveHud(activeList, true), GUIContent.none, GUIStyle.none);
                    if (_activeListRect.position != prevActive.position) MarkConfigDirty();
                }
                else
                {
                    GUI.BeginGroup(_activeListRect);
                    DrawActiveHud(activeList, false);
                    GUI.EndGroup();
                }
            }

            DrawToastsOverlay();

            if (!_splashFinished)
            {
                _splashStarted = true;
                DrawSplashScreen();
                return;
            }

            if (!_isOpen) return;

            Color prevColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _menuAnimAlpha);

            Rect fullScreen = new Rect(0, 0, Screen.width, Screen.height);

            GUI.DrawTexture(fullScreen, _texBackdrop);
            if (_isOpen)
                GUI.Button(fullScreen, GUIContent.none, GUIStyle.none);
            // 6. Основные окна меню
            Rect prevTop = _topBarRect;
            _topBarRect = GUI.Window(9901, _topBarRect, DrawTopBar, GUIContent.none, GUIStyle.none);
            if (_topBarRect.position != prevTop.position) MarkConfigDirty();
            Rect prevC1 = _col1Rect;
            _col1Rect.height = _col1Collapsed ? 34f : 275f;
            _col1Rect = GUI.Window(9902, _col1Rect, DrawCol1Network, GUIContent.none, GUIStyle.none);
            if (_col1Rect.position != prevC1.position) MarkConfigDirty();
            Rect prevC2 = _col2Rect;
            _col2Rect.height = _col2Collapsed ? 34f : 515f;
            _col2Rect = GUI.Window(9903, _col2Rect, DrawCol2Players, GUIContent.none, GUIStyle.none);
            if (_col2Rect.position != prevC2.position) MarkConfigDirty();
            Rect prevC3 = _col3Rect;
            _col3Rect.height = _col3Collapsed ? 34f : 515f;
            _col3Rect = GUI.Window(9904, _col3Rect, DrawCol3World, GUIContent.none, GUIStyle.none);
            if (_col3Rect.position != prevC3.position) MarkConfigDirty();
            Rect prevC4 = _col4Rect;
            _col4Rect.height = _col4Collapsed ? 34f : 385f;
            _col4Rect = GUI.Window(9905, _col4Rect, DrawCol4Media, GUIContent.none, GUIStyle.none);
            if (_col4Rect.position != prevC4.position) MarkConfigDirty();
            // 7. Кастомный курсор поверх всего
            if (_isOpen)
            {
                Vector2 mPos = Event.current.mousePosition;
                GUI.DrawTexture(new Rect(mPos.x, mPos.y, 4, 4), _texCursor);
                GUI.Label(new Rect(mPos.x - 2, mPos.y - 4, 24, 24), "↖", _styleCursor);
            }
            GUI.color = prevColor;
        }
        private void DrawActiveHud(List<string> items, bool draggable)

        {
            float w = _activeListRect.width;
            float h = _activeListRect.height;
            GUI.DrawTexture(new Rect(0, 0, w, h), _texBorder);
            GUI.DrawTexture(new Rect(1, 1, w - 2, h - 2), _texBgCard);
            GUI.DrawTexture(new Rect(1, 1, w - 2, 22), _texBgHeader);
            GUI.DrawTexture(new Rect(w - 3, 1, 2, h - 2), _texCoverAccent);
            GUI.Label(new Rect(8, 1, w - 18, 22), "АКТИВНЫЕ ФУНКЦИИ", _styleSectionLabel);
            for (int i = 0; i < items.Count; i++)
            {
                GUI.Label(new Rect(8, 24 + i * 20f, w - 18, 19f), items.ElementAt(i), _styleActiveHudItem);
            }
            if (draggable)
                GUI.DragWindow(new Rect(0, 0, w, h));
        }
        private void DrawToastsOverlay()
        {
            if (_toasts.Count == 0) return;
            float boxW = 245f;
            float boxH = 44f;
            float startX = Screen.width - boxW - 20f;
            float currentY = Screen.height - boxH - 20f;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                var t = _toasts.ElementAt(i);
                Rect r = new Rect(startX, currentY, boxW, boxH);
                GUI.DrawTexture(r, _texBorder);
                GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), _texBgCard);
                GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, 3f, r.height - 2), t.IsPositive ? _texCoverAccent : _texToastOff);
                GUI.Label(new Rect(r.x + 10, r.y + 5, r.width - 16, 18), t.Title, _styleTrackName);
                GUI.Label(new Rect(r.x + 10, r.y + 22, r.width - 16, 16), t.Subtitle, _styleTrackSub);
                currentY -= (boxH + 8f);
            }
        }
        private void DrawCardFrame(Rect rect, string title, ref bool collapsed, out bool closeClicked)
        {
            closeClicked = false;
            GUI.DrawTexture(new Rect(0, 0, rect.width, rect.height), _texBorder);
            GUI.DrawTexture(new Rect(1, 1, rect.width - 2, rect.height - 2), _texBgCard);
            GUI.DrawTexture(new Rect(1, 1, rect.width - 2, 32), _texBgHeader);
            if (!collapsed)
                GUI.DrawTexture(new Rect(1, 33, rect.width - 2, 1), _texBorder);
            GUI.Label(new Rect(14, 1, rect.width - 70, 32), title, _styleCardTitle);
            Rect foldRect = new Rect(rect.width - 52, 5, 22, 22);
            if (foldRect.Contains(Event.current.mousePosition))
                GUI.DrawTexture(foldRect, _texHover);
            if (GUI.Button(foldRect, collapsed ? "+" : "-", _styleHeaderBtn))
            {
                collapsed = !collapsed;
                MarkConfigDirty();
            }
            Rect closeRect = new Rect(rect.width - 28, 5, 22, 22);
            if (closeRect.Contains(Event.current.mousePosition))
                GUI.DrawTexture(closeRect, _texHover);
            if (GUI.Button(closeRect, "x", _styleHeaderBtn))
                closeClicked = true;
        }
        private int DrawSubTabs(float y, float width, int currentTab, string tab1, string tab2)
        {
            float tabW = (width - 20f) * 0.5f;
            Rect r1 = new Rect(8f, y, tabW, 24f);
            Rect r2 = new Rect(12f + tabW, y, tabW, 24f);
            GUI.DrawTexture(r1, currentTab == 0 ? _texActiveRow : _texBtnBg);
            if (currentTab == 0) GUI.DrawTexture(new Rect(r1.x, r1.yMax - 2f, r1.width, 2f), _texCoverAccent);
            GUI.Label(r1, tab1, currentTab == 0 ? _styleItemActive : _styleHeaderBtn);
            if (GUI.Button(r1, GUIContent.none, GUIStyle.none)) currentTab = 0;
            GUI.DrawTexture(r2, currentTab == 1 ? _texActiveRow : _texBtnBg);
            if (currentTab == 1) GUI.DrawTexture(new Rect(r2.x, r2.yMax - 2f, r2.width, 2f), _texCoverAccent);
            GUI.Label(r2, tab2, currentTab == 1 ? _styleItemActive : _styleHeaderBtn);
            if (GUI.Button(r2, GUIContent.none, GUIStyle.none)) currentTab = 1;
            return currentTab;
        }
        private void DrawSectionHeader(float y, float width, string text)
        {
            GUI.Label(new Rect(14, y, width - 28, 18), text.ToUpper(), _styleSectionLabel);
        }
        private float DrawSliderRow(float y, float width, string label, float value, float min, float max, string valueFormat)
        {
            GUI.Label(new Rect(14, y, width - 80, 16), label, _styleTrackSub);
            GUI.Label(new Rect(width - 75, y, 61, 16), string.Format(valueFormat, value), _styleSliderVal);
            Rect barRect = new Rect(14, y + 17f, width - 28, 6f);
            GUI.DrawTexture(barRect, _texSliderTrack);
            float ratio = Mathf.Clamp01((value - min) / (max - min));
            GUI.DrawTexture(new Rect(barRect.x, barRect.y, barRect.width * ratio, barRect.height), _texCoverAccent);
            float knobX = barRect.x + barRect.width * ratio - 4f;
            GUI.DrawTexture(new Rect(knobX, barRect.y - 2f, 8f, 10f), _texCursor);
            Rect hitRect = new Rect(barRect.x - 4f, barRect.y - 5f, barRect.width + 8f, 16f);
            if (hitRect.Contains(Event.current.mousePosition) && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag) && Event.current.button == 0)
            {
                float newRatio = Mathf.Clamp01((Event.current.mousePosition.x - barRect.x) / barRect.width);
                float newVal = Mathf.Lerp(min, max, newRatio);
                if (!Mathf.Approximately(newVal, value))
                    MarkConfigDirty();
                Event.current.Use();
                return newVal;
            }
            return value;
        }
        private bool DrawToggleRow(float y, float width, string label, bool state, string actionId)
        {
            Rect rowRect = new Rect(6, y, width - 12, 26);
            bool hovered = rowRect.Contains(Event.current.mousePosition);
            if (hovered) GUI.DrawTexture(rowRect, _texHover);
            else if (state) GUI.DrawTexture(rowRect, _texActiveRow);
            if (hovered && Event.current.type == EventType.MouseDown && Event.current.button == 2)
            {
                _bindingTargetId = actionId;
                PushToast("Назначение бинда", "Нажмите клавишу (ESC - сброс)", true);
                Event.current.Use();
            }
            string bindText = GetBindLabel(actionId);
            float rightOffset = state ? 34f : 14f;
            GUI.Label(new Rect(14, y, width - 85, 26), label, state ? _styleItemActive : _styleItemText);
            if (!string.IsNullOrEmpty(bindText))
            {
                GUI.Label(new Rect(width - 95, y, 95 - rightOffset, 26), $"[{bindText}]", _styleBindTag);
            }
            if (state)
                GUI.Label(new Rect(width - 34, y, 20, 26), "✓", _styleCheckmark);
            if (GUI.Button(rowRect, GUIContent.none, GUIStyle.none))
                return !state;
            return state;
        }
        private bool DrawActionRow(float y, float width, string label, string actionId)
        {
            Rect rowRect = new Rect(6, y, width - 12, 26);
            bool hovered = rowRect.Contains(Event.current.mousePosition);
            if (hovered) GUI.DrawTexture(rowRect, _texHover);
            if (hovered && Event.current.type == EventType.MouseDown && Event.current.button == 2)
            {
                _bindingTargetId = actionId;
                PushToast("Назначение бинда", "Нажмите клавишу (ESC - сброс)", true);
                Event.current.Use();
            }
            string bindText = GetBindLabel(actionId);
            GUI.Label(new Rect(14, y, width - 85, 26), label, hovered ? _styleItemActive : _styleItemText);
            if (!string.IsNullOrEmpty(bindText))
            {
                GUI.Label(new Rect(width - 85, y, 71, 26), $"[{bindText}]", _styleBindTag);
            }
            return GUI.Button(rowRect, GUIContent.none, GUIStyle.none);
        }
        private bool DrawStyledButton(Rect rect, string label)
        {
            bool hovered = rect.Contains(Event.current.mousePosition);
            GUI.DrawTexture(rect, _texBorder);
            GUI.DrawTexture(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), hovered ? _texHover : _texBtnBg);
            GUI.Label(rect, label, _styleMediaBtn);
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }
        private void DrawTopBar(int id)
        {
            float w = _topBarRect.width;
            float h = _topBarRect.height;
            GUI.DrawTexture(new Rect(0, 0, w, h), _texBorder);
            GUI.DrawTexture(new Rect(1, 1, w - 2, h - 2), _texBgHeader);
            GUI.Label(new Rect(14, 0, 100, h), "REPO MENU", _styleBrand);
            int pingVal = PhotonNetwork.InRoom ? PhotonNetwork.GetPing() : 0;
            GUI.Label(new Rect(112, 0, 145, h), $"FPS: {_currentFps}  |  PING: {pingVal}ms", _styleMetrics);
            Rect resetBtn = new Rect(265, 5, 105, 24);
            if (resetBtn.Contains(Event.current.mousePosition))
                GUI.DrawTexture(resetBtn, _texHover);
            if (GUI.Button(resetBtn, "Сброс окон", _styleHeaderBtn))
            {
                _topBarRect = new Rect((Screen.width - 660f) * 0.5f, 18f, 660f, 34f);
                _col1Rect = new Rect(25, 75, 245, 275);
                _col2Rect = new Rect(285, 75, 255, 515);
                _col3Rect = new Rect(555, 75, 255, 515);
                _col4Rect = new Rect(825, 75, 255, 385);
                _activeListRect = new Rect(Screen.width - 235f, 18f, 215f, 100f);
                _col1Collapsed = _col2Collapsed = _col3Collapsed = _col4Collapsed = false;
                MarkConfigDirty();
                PushToast("Интерфейс", "Позиции окон сброшены", true);
            }
            GUI.Label(new Rect(380, 0, w - 394, h), "СКМ по строке — бинд", _styleStatus);
            GUI.DragWindow(new Rect(0, 0, w, h));
        }
        private void DrawCol1Network(int id)
        {
            DrawCardFrame(_col1Rect, "Сеть и Игроки", ref _col1Collapsed, out bool close);
            if (close) _isOpen = false;
            if (!_col1Collapsed)
            {
                float w = _col1Rect.width;
                DrawSectionHeader(40, w, "Соединение и доступ");
                bool newPing = DrawToggleRow(58, w, "Нулевой пинг", _pingZeroOn, "ping_zero");
                if (newPing != _pingZeroOn) SetPingZero(newPing);
                bool newShare = DrawToggleRow(86, w, "Обход SharePermissions", _patchShareOn, "patch_share");
                if (newShare != _patchShareOn)
                {
                    _patchShareOn = newShare;
                    MarkConfigDirty();
                    PushToast("SharePermissions", _patchShareOn ? "Вкл" : "Выкл", _patchShareOn);
                }
                DrawSectionHeader(118, w, "Телепорт к игроку в лобби");
                if (GameDirector.instance != null && GameDirector.instance.PlayerList != null)
                {
                    float y = 138f;
                    int shown = 0;
                    foreach (var p in GameDirector.instance.PlayerList)
                    {
                        if (p == null || p == PlayerAvatar.instance) continue;
                        string pName = (_playerNameField != null ? (_playerNameField.GetValue(p) as string) : null) ?? p.name;
                        if (DrawStyledButton(new Rect(14, y, w - 28f, 24f), $"ТП -> {pName}"))
                        {
                            RunTeleportToSpecificPlayer(p);
                        }
                        y += 28f;
                        shown++;
                        if (shown >= 4) break;
                    }
                    if (shown == 0)
                        GUI.Label(new Rect(14, 138f, w - 28f, 22f), "Других игроков пока нет", _styleTrackSub);
                }
                else
                {
                    GUI.Label(new Rect(14, 138f, w - 28f, 22f), "Зайдите в лобби или матч", _styleTrackSub);
                }
            }
            GUI.DragWindow(new Rect(0, 0, _col1Rect.width, 32));
        }
        private void DrawCol2Players(int id)
        {
            DrawCardFrame(_col2Rect, "Игрока", ref _col2Collapsed, out bool close);
            if (close) _isOpen = false;
            if (!_col2Collapsed)
            {
                float w = _col2Rect.width;
                _col2Tab = DrawSubTabs(38f, w, _col2Tab, "Персонаж", "Движение и Камера");
                if (_col2Tab == 0)
                {
                    DrawSectionHeader(68, w, "Выживание и экипировка");
                    bool newGod = DrawToggleRow(86, w, "Бессмертие (God Mode)", _godModeOn, "god_mode");
                    if (newGod != _godModeOn)
                    {
                        _godModeOn = newGod;
                        MarkConfigDirty();
                        PushToast("Бессмертие", _godModeOn ? "Вкл" : "Выкл", _godModeOn);
                    }
                    bool newStam = DrawToggleRow(114, w, "Бесконечная стамина", _infStaminaOn, "inf_stamina");
                    if (newStam != _infStaminaOn)
                    {
                        _infStaminaOn = newStam;
                        MarkConfigDirty();
                        PushToast("Беск. стамина", _infStaminaOn ? "Вкл" : "Выкл", _infStaminaOn);
                    }
                    bool newBat = DrawToggleRow(142, w, "Бесконечная батарея", _infBatteryOn, "inf_battery");
                    if (newBat != _infBatteryOn)
                    {
                        _infBatteryOn = newBat;
                        MarkConfigDirty();
                        PushToast("Беск. батарея", _infBatteryOn ? "Вкл" : "Выкл", _infBatteryOn);
                    }
                    bool newRag = DrawToggleRow(170, w, "Anti-Ragdoll (Анти-стан)", _antiRagdollOn, "anti_ragdoll");
                    if (newRag != _antiRagdollOn)
                    {
                        _antiRagdollOn = newRag;
                        MarkConfigDirty();
                        PushToast("Anti-Ragdoll", _antiRagdollOn ? "Вкл" : "Выкл", _antiRagdollOn);
                    }
                    bool newFall = DrawToggleRow(198, w, "Без урона от падения", _noFallDamageOn, "no_fall");
                    if (newFall != _noFallDamageOn)
                    {
                        _noFallDamageOn = newFall;
                        MarkConfigDirty();
                        PushToast("Без урона падения", _noFallDamageOn ? "Вкл" : "Выкл", _noFallDamageOn);
                    }
                    DrawSectionHeader(232, w, "Захват предметов");
                    bool newGrab = DrawToggleRow(250, w, "Дальний захват", _superGrabOn, "super_grab");
                    if (newGrab != _superGrabOn) SetSuperGrab(newGrab);
                    _grabRangeValue = DrawSliderRow(278, w, "Дистанция луча", _grabRangeValue, 5f, 50f, "{0:F0}м");
                    DrawSectionHeader(314, w, "Взаимодействие (Hadset)");
                    bool newHadset = DrawToggleRow(332, w, "Обход проверки хоста", _hadsetBypassOn, "hadset_bypass");
                    if (newHadset != _hadsetBypassOn)
                    {
                        _hadsetBypassOn = newHadset;
                        MarkConfigDirty();
                        PushToast("Hadset Bypass", _hadsetBypassOn ? "Вкл" : "Выкл", _hadsetBypassOn);
                    }
                    if (DrawActionRow(362, w, "Сесть на игрока рядом", "hadset_sit"))
                        RunHadsetSit();
                }
                else
                {
                    DrawSectionHeader(68, w, "Передвижение");
                    bool newSpeed = DrawToggleRow(86, w, "Быстрый бег", _speedHackOn, "speed_hack");
                    if (newSpeed != _speedHackOn) SetSpeedHack(newSpeed);
                    _speedMultiplier = DrawSliderRow(114, w, "Множитель скорости", _speedMultiplier, 1.0f, 5.0f, "{0:F1}x");
                    bool newJump = DrawToggleRow(148, w, "Супер-прыжок", _superJumpOn, "super_jump");
                    if (newJump != _superJumpOn) SetSuperJump(newJump);
                    _jumpMultiplier = DrawSliderRow(176, w, "Сила прыжка", _jumpMultiplier, 1.0f, 4.0f, "{0:F1}x");
                    bool newNoclip = DrawToggleRow(210, w, "Полёт / Noclip", _noclipOn, "noclip");
                    if (newNoclip != _noclipOn) SetNoclip(newNoclip);
                    DrawSectionHeader(246, w, "Камера и обзор");
                    bool newFov = DrawToggleRow(264, w, "Угол обзора (FOV)", _customFovOn, "custom_fov");
                    if (newFov != _customFovOn) SetCustomFov(newFov);
                    _fovValue = DrawSliderRow(292, w, "Значение FOV", _fovValue, 60f, 130f, "{0:F0}°");
                    bool newShake = DrawToggleRow(326, w, "Без тряски камеры", _noShakeOn, "no_shake");
                    if (newShake != _noShakeOn)
                    {
                        _noShakeOn = newShake;
                        MarkConfigDirty();
                        PushToast("Тряска камеры", _noShakeOn ? "Отключена" : "Включена", _noShakeOn);
                    }

                    bool newOrtho = DrawToggleRow(354, w, "Ортогональная камера", _orthoCamOn, "ortho_cam");
                    if (newOrtho != _orthoCamOn) SetOrthoCam(newOrtho);
                    _orthoSize = DrawSliderRow(382, w, "Масштаб орто-камеры", _orthoSize, 2.0f, 20.0f, "{0:F1}");
                }
            }

            GUI.DragWindow(new Rect(0, 0, _col2Rect.width, 32));
        }

        private void DrawCol3World(int id)
        {
            DrawCardFrame(_col3Rect, "Мир и ESP", ref _col3Collapsed, out bool close);
            if (close) _isOpen = false;
            if (!_col3Collapsed)
            {
                float w = _col3Rect.width;
                _col3Tab = DrawSubTabs(38f, w, _col3Tab, "ESP и Визуал", "Лут и Мир");
                if (_col3Tab == 0)
                {
                    DrawSectionHeader(68, w, "Подсветка (ESP)");
                    bool newEspPl = DrawToggleRow(86, w, "ESP на игроков", _espPlayersOn, "esp_players");
                    if (newEspPl != _espPlayersOn) { _espPlayersOn = newEspPl; MarkConfigDirty(); PushToast("ESP Игроки", _espPlayersOn ? "Вкл" : "Выкл", _espPlayersOn); }
                    bool newEspEnemy = DrawToggleRow(114, w, "ESP на врагов", _espEnemiesOn, "esp_enemies");
                    if (newEspEnemy != _espEnemiesOn) { _espEnemiesOn = newEspEnemy; RefreshSceneCache(); MarkConfigDirty(); PushToast("ESP Враги", _espEnemiesOn ? "Вкл" : "Выкл", _espEnemiesOn); }
                    bool newEspItem = DrawToggleRow(142, w, "ESP на предметы", _espItemsOn, "esp_items");
                    if (newEspItem != _espItemsOn) { _espItemsOn = newEspItem; RefreshSceneCache(); MarkConfigDirty(); PushToast("ESP Предметы", _espItemsOn ? "Вкл" : "Выкл", _espItemsOn); }
                    bool newEspEx = DrawToggleRow(170, w, "ESP на точки сдачи", _espExtractionOn, "esp_extract");
                    if (newEspEx != _espExtractionOn) { _espExtractionOn = newEspEx; RefreshSceneCache(); MarkConfigDirty(); PushToast("ESP Точки сдачи", _espExtractionOn ? "Вкл" : "Выкл", _espExtractionOn); }
                    DrawSectionHeader(204, w, "Настройки ESP и Радара");
                    bool newTracers = DrawToggleRow(222, w, "Линии-трейсеры", _espTracersOn, "esp_tracers");
                    if (newTracers != _espTracersOn) { _espTracersOn = newTracers; MarkConfigDirty(); }
                    bool newTopLoot = DrawToggleRow(250, w, "Подсветка ТОП-3 лута", _espTopLootOn, "esp_toploot");
                    if (newTopLoot != _espTopLootOn) { _espTopLootOn = newTopLoot; MarkConfigDirty(); }
                    _minItemValueFilter = DrawSliderRow(280, w, "Мин. цена лута", _minItemValueFilter, 0f, 10000f, "{0:F0}$");
                    bool newAlert = DrawToggleRow(314, w, "Радар опасности (<12м)", _enemyAlertOn, "enemy_alert");
                    if (newAlert != _enemyAlertOn) { _enemyAlertOn = newAlert; MarkConfigDirty(); }
                    DrawSectionHeader(348, w, "Освещение и туман");
                    bool newNoFog = DrawToggleRow(366, w, "Убрать чёрный туман", _noFogOn, "no_fog");
                    if (newNoFog != _noFogOn) SetNoFog(newNoFog);
                    bool newFb = DrawToggleRow(394, w, "Fullbright (Свет вокруг)", _fullbrightOn, "fullbright");
                    if (newFb != _fullbrightOn) SetFullbright(newFb);
                }
                else
                {
                    DrawSectionHeader(68, w, "Защита и контроль");
                    bool newUnbreak = DrawToggleRow(86, w, "Неразбиваемый лут", _unbreakableLootOn, "unbreakable");
                    if (newUnbreak != _unbreakableLootOn) SetUnbreakableLoot(newUnbreak);
                    bool newFreeze = DrawToggleRow(114, w, "Заморозка монстров", _freezeEnemiesOn, "freeze_enemies");
                    if (newFreeze != _freezeEnemiesOn) SetFreezeEnemies(newFreeze);
                    if (DrawActionRow(144, w, "Телепорт всех предметов", "tp_items"))
                        RunTeleportAllItems();
                    DrawSectionHeader(180, w, "Спавнер ценностей");
                    string curPrefabName = _spawnPrefabs.ElementAtOrDefault(_selectedSpawnIdx) ?? "Нет префабов";
                    if (DrawStyledButton(new Rect(14, 200, 28f, 26f), "<"))
                    {
                        if (_spawnPrefabs.Count > 0)
                            _selectedSpawnIdx = (_selectedSpawnIdx - 1 + _spawnPrefabs.Count) % _spawnPrefabs.Count;
                    }
                    GUI.DrawTexture(new Rect(45, 200, w - 90f, 26f), _texActiveRow);
                    GUI.Label(new Rect(50, 200, w - 100f, 26f), curPrefabName, _styleTrackName);
                    if (DrawStyledButton(new Rect(w - 42f, 200, 28f, 26f), ">"))
                    {
                        if (_spawnPrefabs.Count > 0)
                            _selectedSpawnIdx = (_selectedSpawnIdx + 1) % _spawnPrefabs.Count;
                    }
                    if (DrawActionRow(230, w, "Заспавнить предмет", "spawn_item"))
                        RunSpawnSelectedItem();
                    DrawSectionHeader(268, w, "Экономика и телепорт");
                    if (DrawActionRow(286, w, "Добавить +10 000$", "add_money"))
                        RunAddMoney(10000);
                    if (DrawActionRow(316, w, "Подрыв всех гранат", "grenade_boom"))
                        RunGrenadeBoom();
                    if (DrawActionRow(346, w, "Телепорт в лобби", "tp_lobby"))
                        RunTPLobby();
                }
            }
            GUI.DragWindow(new Rect(0, 0, _col3Rect.width, 32));
        }
        private void DrawCol4Media(int id)
        {
            DrawCardFrame(_col4Rect, "Медиа и Стиль", ref _col4Collapsed, out bool close);
            if (close) _isOpen = false;
            if (!_col4Collapsed)
            {
                float w = _col4Rect.width;
                DrawSectionHeader(42, w, "Сейчас играет");
                Rect mediaBox = new Rect(14, 62, w - 28, 52);
                GUI.DrawTexture(mediaBox, _texBorder);
                GUI.DrawTexture(new Rect(mediaBox.x + 1, mediaBox.y + 1, mediaBox.width - 2, mediaBox.height - 2), _texActiveRow);
                float coverSize = 42f;
                Rect coverFrame = new Rect(mediaBox.x + 5, mediaBox.y + 5, coverSize, coverSize);
                GUI.DrawTexture(coverFrame, _coverTexture != null ? _texCoverAccent : _texBorder);
                Rect coverInner = new Rect(coverFrame.x + 1.5f, coverFrame.y + 1.5f, coverSize - 3f, coverSize - 3f);
                if (_coverTexture != null)
                {
                    GUI.DrawTexture(coverInner, _coverTexture, ScaleMode.ScaleAndCrop);
                }
                else
                {
                    GUI.DrawTexture(coverInner, _texBtnBg);
                    GUI.Label(coverInner, "♪", _styleMediaBtn);
                }
                float textX = coverFrame.xMax + 8f;
                float textW = mediaBox.xMax - textX - 6f;
                GUI.Label(new Rect(textX, mediaBox.y + 7f, textW, 18f), _nowPlayingTitle, _styleTrackName);
                GUI.Label(new Rect(textX, mediaBox.y + 26f, textW, 16f), string.IsNullOrEmpty(_nowPlayingArtist) ? "Системный плеер" : _nowPlayingArtist, _styleTrackSub);
                DrawSectionHeader(122, w, "Воспроизведение и звук");
                float btnW = (w - 36) / 3f;
                if (DrawStyledButton(new Rect(14, 142, btnW, 28), "|<<"))
                {
                    SendMediaKey(VK_MEDIA_PREV_TRACK);
                    PushToast("Медиа", "Предыдущий трек", true);
                }
                if (DrawStyledButton(new Rect(18 + btnW, 142, btnW, 28), ">||"))
                {
                    SendMediaKey(VK_MEDIA_PLAY_PAUSE);
                    PushToast("Медиа", "Пауза / Воспроизведение", true);
                }
                if (DrawStyledButton(new Rect(22 + btnW * 2f, 142, btnW, 28), ">>|"))
                {
                    SendMediaKey(VK_MEDIA_NEXT_TRACK);
                    PushToast("Медиа", "Следующий трек", true);
                }
                if (DrawStyledButton(new Rect(14, 174, btnW, 26), "VOL -"))
                {
                    SendMediaKey(VK_VOLUME_DOWN);
                    PushToast("Громкость", "Тише", true);
                }
                if (DrawStyledButton(new Rect(18 + btnW, 174, btnW, 26), "MUTE"))
                {
                    SendMediaKey(VK_VOLUME_MUTE);
                    PushToast("Громкость", "Звук Вкл / Выкл", false);
                }
                if (DrawStyledButton(new Rect(22 + btnW * 2f, 174, btnW, 26), "VOL +"))
                {
                    SendMediaKey(VK_VOLUME_UP);
                    PushToast("Громкость", "Громче", true);
                }

                DrawSectionHeader(210, w, "Оформление меню");
                    float prevOp = _menuOpacity;
                    _menuOpacity = DrawSliderRow(230, w, "Прозрачность окон", _menuOpacity, 0.45f, 1.0f, "{0:P0}");
                    if (!Mathf.Approximately(prevOp, _menuOpacity))
                    {
                        RebuildDynamicTextures();
                    }

                    GUI.Label(new Rect(14, 264, w - 28, 16), "Цвет акцента", _styleTrackSub);
                    float cBtnW = (w - 44f) / 5f;
                    for (int i = 0; i < 5; i++)
                    {
                        Rect cRect = new Rect(14 + i * (cBtnW + 4f), 284f, cBtnW, 24f);
                        bool selected = (_accentColorIndex == i);
                        GUI.DrawTexture(cRect, selected ? _texCursor : _texBorder);
                        var swatchTex = MakeTex(AccentColors[i]);
                        GUI.DrawTexture(new Rect(cRect.x + 2f, cRect.y + 2f, cRect.width - 4f, cRect.height - 4f), swatchTex);
                        UnityEngine.Object.Destroy(swatchTex);

                        if (GUI.Button(cRect, GUIContent.none, GUIStyle.none))
                        {
                            _accentColorIndex = i;
                            RebuildDynamicTextures();
                            MarkConfigDirty();
                            PushToast("Цвет акцента", AccentNames[i], true);
                        }
                    }

                    if (DrawStyledButton(new Rect(14, 320, w - 28, 28), "Обновить список лута для спавна"))
                    {
                        RefreshSpawnPrefabsList();
                        PushToast("Спавнер", $"Найдено префабов: {_spawnPrefabs.Count}", true);
                    }
                } // <-- ЗДЕСЬ ОСТАЁТСЯ ТОЛЬКО ОДНА СКОБКА ОТ if (!_col4Collapsed)

                GUI.DragWindow(new Rect(0, 0, _col4Rect.width, 32));
            }


        private void DrawSplashScreen()
        {
            float progress = Mathf.Clamp01(1f - (_splashTimer / SplashDuration));

            float fade = _splashTimer < 0.4f ? Mathf.Clamp01(_splashTimer / 0.4f) : Mathf.Clamp01(progress * 5f);

            Color prevCol = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, fade);

            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _texBackdrop);

            float boxW = 360f;
            float boxH = 145f;
            float x = (Screen.width - boxW) * 0.5f;
            float y = (Screen.height - boxH) * 0.5f;

            GUI.DrawTexture(new Rect(x, y, boxW, boxH), _texBorder);
            GUI.DrawTexture(new Rect(x + 1, y + 1, boxW - 2, boxH - 2), _texBgCard);
            GUI.DrawTexture(new Rect(x + 1, y + 1, boxW - 2, 3f), _texCoverAccent);

            var titleStyle = new GUIStyle(_styleBrand) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(x, y + 18f, boxW, 30f), "REPO MENU", titleStyle);

            var subStyle = new GUIStyle(_styleSectionLabel) { fontSize = 10, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(x, y + 46f, boxW, 18f), "CUSTOM MOD CLIENT  •  VERSION 4.1", subStyle);

            string stageText = progress < 0.35f ? "Инициализация ядра и рефлексии..."
                             : progress < 0.75f ? "Загрузка модулей ESP и защиты..."
                             : "Готово к работе!";

            var stageStyle = new GUIStyle(_styleTrackSub) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(x + 20f, y + 72f, boxW - 40f, 18f), stageText, stageStyle);

            Rect barBg = new Rect(x + 28f, y + 96f, boxW - 56f, 6f);
            GUI.DrawTexture(barBg, _texSliderTrack);
            GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * progress, barBg.height), _texCoverAccent);

            var hintStyle = new GUIStyle(_styleStatus) { fontSize = 10, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(x, y + 112f, boxW, 20f), "Нажмите [INSERT] для открытия меню", hintStyle);

            GUI.color = prevCol;
        }
    }
}
