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
        private Rect _stylePanelRect = new Rect(825, 300, 255, 192);
        private bool _stylePanelCollapsed;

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
        private sealed class MediaFrame
        {
            public readonly string Title;
            public readonly string Artist;
            public readonly byte[] Cover;

            public MediaFrame(string title, string artist, byte[] cover)
            {
                Title = title;
                Artist = artist;
                Cover = cover;
            }
        }

        private MediaFrame _pendingMediaFrame;
        private readonly object _mediaGate = new object();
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

            _texBgCard = MakeTex(_winterTheme
                ? new Color(0.055f, 0.105f, 0.18f, _menuOpacity)
                : new Color(0.08f, 0.085f, 0.09f, _menuOpacity));
            Color ac = AccentColors.ElementAtOrDefault(_accentColorIndex);
            if (ac.a <= 0f) ac = AccentColors.First();
            if (_winterTheme)
                ac = Color.Lerp(ac, new Color(0.65f, 0.89f, 1f, 1f), 0.72f);
            _texCoverAccent = MakeTex(ac);

            if (_styleMetrics != null) _styleMetrics.normal.textColor = ac;
            if (_styleSliderVal != null) _styleSliderVal.normal.textColor = ac;
        }

        private void StartMediaWatcher()
        {
            lock (_mediaGate)
            {
                if (_mediaReaderThread != null && _mediaReaderThread.IsAlive) return;
                _mediaWatcherRunning = true;
                _mediaReaderThread = new Thread(ReadMediaWorker) { IsBackground = true };
                _mediaReaderThread.Start();
            }
        }

        private void ReadMediaWorker()
        {
            Process process = null;
            try
            {
                    string psScript =
                        "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " +
                        "Add-Type -AssemblyName System.Runtime.WindowsRuntime; " +
                        "$null = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime]; " +
                        "$null = [Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime]; " +
                        "$null = [Windows.Storage.Streams.IRandomAccessStreamWithContentType, Windows.Storage.Streams, ContentType=WindowsRuntime]; " +
                        "$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters().ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1); " +
                        "function Await($op, $type) { $asTaskGeneric.MakeGenericMethod($type).Invoke($null, @($op)).GetAwaiter().GetResult() }; " +
                        "$lastTitle = ''; $lastArtist = ''; $lastSource = ''; $hasCover = $false; " +
                        "while ($true) { " +
                        "  try { " +
                        "    $mgr = Await ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]); " +
                        "    $session = $mgr.GetCurrentSession(); " +
                        "    if ($session) { " +
                        "      $props = Await ($session.TryGetMediaPropertiesAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties]); " +
                        "      $t = $props.Title; $a = $props.Artist; $source = $session.SourceAppUserModelId; " +
                        "      if ($t -or $a) { " +
                        "        if ($t -cne $lastTitle -or $a -cne $lastArtist -or $source -cne $lastSource) { $lastTitle = $t; $lastArtist = $a; $lastSource = $source; $hasCover = $false; } " +
                        "        if (-not $hasCover) { " +
                        "          $b64 = ''; " +
                        "          if ($props.Thumbnail) { " +
                        "            try { " +
                        "              $stream = Await ($props.Thumbnail.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType]); " +
                        "              $size = [uint32]$stream.Size; " +
                        "              if ($size -gt 0 -and $size -lt 2097152) { " +
                        "                $reader = [Windows.Storage.Streams.DataReader]::new($stream.GetInputStreamAt(0)); " +
                        "                $null = Await ($reader.LoadAsync($size)) ([uint32]); " +
                        "                $bytes = New-Object byte[] $size; " +
                        "                $reader.ReadBytes($bytes); " +
                        "                $b64 = [Convert]::ToBase64String($bytes); " +
                        "                $hasCover = $true; " +
                        "              } " +
                        "            } catch {} " +
                        "          } " +
                        "          Write-Output ('TRACK|' + ($t -replace '[|\\r\\n]',' ') + '|' + ($a -replace '[|\\r\\n]',' ') + '|' + $b64); " +
                        "        } " +
                        "      } else { $lastTitle = ''; $hasCover = $false; Write-Output 'NONE'; } " +
                        "    } else { $lastTitle = ''; $hasCover = $false; Write-Output 'NONE'; } " +
                        "  } catch { $lastTitle = ''; $hasCover = $false; Write-Output 'NONE'; } " +
                        "  Start-Sleep -Seconds 2; " +
                        "}";


                var psi = new ProcessStartInfo
                {
                    FileName = System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.System),
                        @"WindowsPowerShell\v1.0\powershell.exe"),
                    Arguments = "-NoProfile -NonInteractive -EncodedCommand " +
                        Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(psScript)),
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                lock (_mediaGate)
                {
                    if (!_mediaWatcherRunning) return;
                    process = Process.Start(psi);
                    _mediaPsProcess = process;
                }

                if (process == null) return;

                while (_mediaWatcherRunning)
                {
                    string line = process.StandardOutput.ReadLine();
                    if (line == null) break;
                    MediaFrame frame = ParseMediaFrame(line);
                    if (frame == null) continue;

                    lock (_mediaGate)
                    {
                        if (_mediaWatcherRunning)
                            Interlocked.Exchange(ref _pendingMediaFrame, frame);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Media watcher: {0}", ex.Message);
            }
            finally
            {
                lock (_mediaGate)
                {
                    if (_mediaWatcherRunning)
                        Interlocked.Exchange(ref _pendingMediaFrame,
                            new MediaFrame("едиасессия недоступна", "", null));

                    _mediaWatcherRunning = false;
                    _mediaPsProcess = null;
                    TryKillMediaProcess(process);
                    process?.Dispose();
                }
            }
        }

        private static MediaFrame ParseMediaFrame(string line)
        {
            if (line == "NONE")
                return new MediaFrame("ичего не играет", "", null);
            if (!line.StartsWith("TRACK|", StringComparison.Ordinal))
                return null;

            var parts = line.Split(new[] { '|' }, 4);
            if (parts.Length < 3) return null;

            byte[] cover = null;
            if (parts.Length == 4 && parts[3].Length != 0)
            {
                try { cover = Convert.FromBase64String(parts[3]); }
                catch (FormatException) { }
            }

            string title = string.IsNullOrWhiteSpace(parts[1])
                ? "ез названия" : parts[1].Trim();
            return new MediaFrame(title, parts[2].Trim(), cover);
        }

        private static void TryKillMediaProcess(Process process)
        {
            if (process == null) return;
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Media watcher: {0}", ex.Message);
            }
        }

        private void StopMediaWatcher()
        {
            lock (_mediaGate)
            {
                _mediaWatcherRunning = false;
                TryKillMediaProcess(_mediaPsProcess);
                Interlocked.Exchange(ref _pendingMediaFrame, null);
            }
            ClearMediaCover();
        }

        private void ClearMediaCover()
        {
            if (_coverTexture != null)
                UnityEngine.Object.Destroy(_coverTexture);
            _coverTexture = null;
        }

        private void UpdateCoverTexture()
        {
            MediaFrame frame = Interlocked.Exchange(ref _pendingMediaFrame, null);
            if (frame == null) return;

            _nowPlayingTitle = frame.Title;
            _nowPlayingArtist = frame.Artist;

            if (frame.Cover == null)
            {
                ClearMediaCover();
                return;
            }

            try
            {
                if (_loadImageMethod == null)
                {
                    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var type = assembly.GetType("UnityEngine.ImageConversion");
                        _loadImageMethod = type?.GetMethod("LoadImage",
                            new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) })
                            ?? type?.GetMethod("LoadImage",
                                new[] { typeof(Texture2D), typeof(byte[]) });
                        if (_loadImageMethod != null) break;
                    }
                }

                if (_loadImageMethod == null)
                {
                    ClearMediaCover();
                    return;
                }

                if (_coverTexture == null)
                {
                    _coverTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    _coverTexture.hideFlags = HideFlags.HideAndDontSave;
                }

                if (!Equals(_loadImageMethod.Invoke(null,
                        (_loadImageMethod.GetParameters().Length == 3 ? new object[] { _coverTexture, frame.Cover, false } : new object[] { _coverTexture, frame.Cover })), true))
                    ClearMediaCover();
            }
            catch (Exception ex)
            {
                ClearMediaCover();
                System.Diagnostics.Trace.TraceWarning("Media cover: {0}", ex.Message);
            }
        }

        private bool _winterTheme;

        private static void SetMenuThemePixel(Texture2D texture, Color color)
        {
            if (texture == null) return;
            texture.SetPixel(0, 0, color);
            texture.Apply();
        }

        private void ApplyMenuPalette()
        {
            SetMenuThemePixel(_texBackdrop, _winterTheme
                ? new Color(0.025f, 0.065f, 0.125f, 0.66f)
                : new Color(0.02f, 0.02f, 0.03f, 0.58f));
            SetMenuThemePixel(_texBgHeader, _winterTheme
                ? new Color(0.10f, 0.20f, 0.33f, 0.98f)
                : new Color(0.11f, 0.115f, 0.12f, 0.98f));
            SetMenuThemePixel(_texBorder, _winterTheme
                ? new Color(0.33f, 0.54f, 0.72f, 1f)
                : new Color(0.22f, 0.23f, 0.25f, 1f));
            SetMenuThemePixel(_texHover, _winterTheme
                ? new Color(0.16f, 0.29f, 0.43f, 1f)
                : new Color(0.17f, 0.17f, 0.19f, 1f));
            SetMenuThemePixel(_texActiveRow, _winterTheme
                ? new Color(0.12f, 0.23f, 0.36f, 1f)
                : new Color(0.14f, 0.145f, 0.16f, 1f));
            SetMenuThemePixel(_texBtnBg, _winterTheme
                ? new Color(0.10f, 0.18f, 0.29f, 1f)
                : new Color(0.12f, 0.12f, 0.14f, 1f));
            SetMenuThemePixel(_texSliderTrack, _winterTheme
                ? new Color(0.11f, 0.20f, 0.31f, 1f)
                : new Color(0.15f, 0.16f, 0.18f, 1f));

            _styleSectionLabel.normal.textColor = _winterTheme
                ? new Color(0.68f, 0.82f, 0.94f)
                : new Color(0.45f, 0.46f, 0.49f);
        }

        private void DrawMenuThemeButton(float width)
        {
            string label = _winterTheme ? "\u0422\u0435\u043C\u0430: \u0417\u0438\u043C\u0430" : "\u0422\u0435\u043C\u0430: \u041A\u043B\u0430\u0441\u0441\u0438\u043A\u0430";
            if (!DrawStyledButton(new Rect(14f, 154f, width - 28f, 26f), label))
                return;

            _winterTheme = !_winterTheme;
            ApplyMenuPalette();
            RebuildDynamicTextures();
            MarkConfigDirty();
        }

        private void DrawWinterSnow(Rect area)
        {
            if (!_isOpen || !_winterTheme || Event.current.type != EventType.Repaint)
                return;

            Color previousColor = GUI.color;
            Texture2D pixel = Texture2D.whiteTexture;
            float time = Time.unscaledTime;
            float travel = area.height + 16f;

            for (int i = 0; i < 72; i++)
            {
                float seed = Mathf.Repeat(i * 0.618034f, 1f);
                float phase = Mathf.Repeat(i * 0.414214f + 0.27f, 1f);
                float drift = Mathf.Sin(time * (0.6f + seed) + i) * 15f;
                float x = area.x + seed * area.width + drift;
                float y = area.y - 8f +
                    Mathf.Repeat(phase * travel + time * (18f + seed * 38f), travel);

                bool large = i % 6 == 0;
                GUI.color = new Color(0.86f, 0.95f, 1f,
                    previousColor.a * (large ? 0.70f : 0.26f + seed * 0.28f));

                if (large)
                {
                    GUI.DrawTexture(new Rect(x - 2f, y, 5f, 1f), pixel);
                    GUI.DrawTexture(new Rect(x, y - 2f, 1f, 5f), pixel);
                }
                else
                {
                    float size = 1.5f + seed * 1.5f;
                    GUI.DrawTexture(new Rect(x, y, size, size), pixel);
                }
            }

            GUI.color = previousColor;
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
            ApplyMenuPalette();
            RebuildDynamicTextures();
            _stylesInited = true;
        }
        private List<string> GetActiveFeatureNames()
        {
            var list = new List<string>();

            if (_godModeOn && !_repoHudHidden.Contains("god_mode")) list.Add("Бессмертие");
            if (_infStaminaOn && !_repoHudHidden.Contains("inf_stamina")) list.Add("Беск. стамина");
            if (_infBatteryOn && !_repoHudHidden.Contains("inf_battery")) list.Add("Беск. батарея");
            if (_antiRagdollOn && !_repoHudHidden.Contains("anti_ragdoll")) list.Add("Anti-Ragdoll");
            if (_noFallDamageOn && !_repoHudHidden.Contains("no_fall")) list.Add("Без урона падения");
            if (_speedHackOn && !_repoHudHidden.Contains("speed_hack")) list.Add($"Бег ({_speedMultiplier:F1}x)");
            if (_superJumpOn && !_repoHudHidden.Contains("super_jump")) list.Add($"Прыжок ({_jumpMultiplier:F1}x)");
            if (_superGrabOn && !_repoHudHidden.Contains("super_grab")) list.Add($"Захват ({_grabRangeValue:F0}м)");
            if (_customFovOn && !_repoHudHidden.Contains("custom_fov")) list.Add($"FOV ({_fovValue:F0}°)");
            if (_orthoCamOn && !_repoHudHidden.Contains("ortho_cam")) list.Add($"Орто-камера ({_orthoSize:F1})");
            if (_unbreakableLootOn && !_repoHudHidden.Contains("unbreakable")) list.Add("Неразбиваемый лут");
            if (_noFogOn && !_repoHudHidden.Contains("no_fog")) list.Add("Без тумана");
            if (_fullbrightOn && !_repoHudHidden.Contains("fullbright")) list.Add("Fullbright");
            if (_noShakeOn && !_repoHudHidden.Contains("no_shake")) list.Add("Без тряски камеры");
            if (_noclipOn && !_repoHudHidden.Contains("noclip")) list.Add("Полёт / Noclip");
            if (_pingZeroOn && !_repoHudHidden.Contains("ping_zero")) list.Add("Нулевой пинг");
            if (_patchShareOn && !_repoHudHidden.Contains("patch_share")) list.Add("SharePermissions");
            if (_hadsetBypassOn && !_repoHudHidden.Contains("hadset_bypass")) list.Add("Hadset Bypass");
            if (_freezeEnemiesOn && !_repoHudHidden.Contains("freeze_enemies")) list.Add("Заморозка монстров");
            if (_espPlayersOn && !_repoHudHidden.Contains("esp_players")) list.Add("ESP: Игроки");
            if (_espEnemiesOn && !_repoHudHidden.Contains("esp_enemies")) list.Add("ESP: Враги");
            if (_espItemsOn && !_repoHudHidden.Contains("esp_items")) list.Add("ESP: Предметы");
            if (_espExtractionOn && !_repoHudHidden.Contains("esp_extract")) list.Add("ESP: Точки сдачи");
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
            DrawWinterSnow(fullScreen);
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
            _col4Rect.height = _col4Collapsed ? 34f : 214f;
            _col4Rect = GUI.Window(9905, _col4Rect, DrawCol4Media, GUIContent.none, GUIStyle.none);
            if (_col4Rect.position != prevC4.position) MarkConfigDirty();
            Rect prevStyle = _stylePanelRect;
            _stylePanelRect.height = _stylePanelCollapsed ? 34f : 192f;
            _stylePanelRect = GUI.Window(9907, _stylePanelRect, DrawStylePanel, GUIContent.none, GUIStyle.none);
            if (_stylePanelRect.position != prevStyle.position) MarkConfigDirty();
            // 7. Кастомный курсор поверх всего
            if (_isOpen)
            {
                Vector2 mPos = Event.current.mousePosition;
                GUI.DrawTexture(new Rect(mPos.x, mPos.y, 4, 4), _texCursor);
                GUI.Label(new Rect(mPos.x - 2, mPos.y - 4, 24, 24), "↖", _styleCursor);
            }
            GUI.color = prevColor;
            Event mouseEvent = Event.current;
            if (mouseEvent.isMouse || mouseEvent.type == EventType.ScrollWheel)
                mouseEvent.Use();
        }
        private void DrawActiveHud(List<string> items, bool draggable)

        {
            float w = _activeListRect.width;
            float h = _activeListRect.height;
            DrawRepoOutline(w, h);
            GUI.DrawTexture(new Rect(1, 1, w - 2, h - 2), _texBgCard);
            DrawRepoHeader(new Rect(1, 1, w - 2, 22));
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
            DrawRepoOutline(rect.width, rect.height);
            GUI.DrawTexture(new Rect(1, 1, rect.width - 2, rect.height - 2), _texBgCard);
            DrawRepoHeader(new Rect(1, 1, rect.width - 2, 32));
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
            GUI.Label(r1, tab1, RepoTabLabel(tab1, tabW, currentTab == 0));
            if (GUI.Button(r1, GUIContent.none, GUIStyle.none)) currentTab = 0;
            GUI.DrawTexture(r2, currentTab == 1 ? _texActiveRow : _texBtnBg);
            if (currentTab == 1) GUI.DrawTexture(new Rect(r2.x, r2.yMax - 2f, r2.width, 2f), _texCoverAccent);
            GUI.Label(r2, tab2, RepoTabLabel(tab2, tabW, currentTab == 1));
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
            Rect row = new Rect(6, y, width - 12, 26);
            bool hovered = row.Contains(Event.current.mousePosition);
            if (hovered || state) GUI.DrawTexture(row, hovered ? _texHover : _texActiveRow);
            if (hovered) CaptureRepoBind(actionId);
            GUI.Label(new Rect(14, y, width - 105, 26),
                state ? "\u2713 " + label : label, state ? _styleItemActive : _styleItemText);
            DrawRepoBind(new Rect(width - 90, y + 2, 64, 22), actionId);
            if (DrawStyledButton(new Rect(width - 24, y + 2, 18, 22),
                _repoHudHidden.Contains(actionId) ? "\u25CB" : "\u25C9"))
            {
                if (!_repoHudHidden.Add(actionId)) _repoHudHidden.Remove(actionId);
                MarkConfigDirty();
            }
            return GUI.Button(new Rect(6, y, width - 97, 26), GUIContent.none, GUIStyle.none)
                ? !state : state;
        }

        private bool DrawActionRow(float y, float width, string label, string actionId)
        {
            Rect row = new Rect(6, y, width - 12, 26);
            bool hovered = row.Contains(Event.current.mousePosition);
            if (hovered)
            {
                GUI.DrawTexture(row, _texHover);
                CaptureRepoBind(actionId);
            }
            GUI.Label(new Rect(14, y, width - 84, 26), label,
                hovered ? _styleItemActive : _styleItemText);
            DrawRepoBind(new Rect(width - 70, y + 2, 64, 22), actionId);
            return GUI.Button(new Rect(6, y, width - 77, 26), GUIContent.none, GUIStyle.none);
        }

        private readonly HashSet<string> _repoHudHidden = new HashSet<string>(StringComparer.Ordinal);
        private GUIStyle _repoTabSelected;
        private GUIStyle _repoTabNormal;

        private GUIStyle RepoTabLabel(string text, float width, bool selected)
        {
            if (_repoTabSelected == null)
            {
                _repoTabSelected = new GUIStyle(_styleMediaBtn);
                _repoTabNormal = new GUIStyle(_styleHeaderBtn);
            }
            GUIStyle style = selected ? _repoTabSelected : _repoTabNormal;
            style.alignment = TextAnchor.MiddleCenter;
            style.wordWrap = false;
            style.padding = new RectOffset(1, 1, 0, 0);
            style.fontSize = 12;
            var content = new GUIContent(text);
            while (style.fontSize > 8 && style.CalcSize(content).x > width)
                style.fontSize--;
            return style;
        }

        private void DrawRepoOutline(float w, float h)
        {
            GUI.DrawTexture(new Rect(0, 0, w, 1), _texBorder);
            GUI.DrawTexture(new Rect(0, h - 1, w, 1), _texBorder);
            GUI.DrawTexture(new Rect(0, 1, 1, h - 2), _texBorder);
            GUI.DrawTexture(new Rect(w - 1, 1, 1, h - 2), _texBorder);
        }

        private void DrawRepoHeader(Rect rect)
        {
            Color old = GUI.color;
            GUI.color = new Color(old.r, old.g, old.b, old.a * _menuOpacity);
            GUI.DrawTexture(rect, _texBgHeader, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        private void CaptureRepoBind(string id)
        {
            Event e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 2) return;
            _bindingTargetId = id;
            e.Use();
        }

        private void DrawRepoBind(Rect rect, string id)
        {
            string key = GetBindLabel(id);
            string tag = string.IsNullOrEmpty(key) ? "[+]" : "[" + key + "]";
            if (rect.Contains(Event.current.mousePosition))
                GUI.DrawTexture(rect, _texHover);

            GUI.Label(rect, new GUIContent(tag, tag), _styleBindTag);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
                _bindingTargetId = id;
        }

        private bool DrawRepoMediaButton(Rect rect, string label, string id)
        {
            if (rect.Contains(Event.current.mousePosition)) CaptureRepoBind(id);
            return DrawStyledButton(rect, label);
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
            DrawRepoOutline(w, h);
            DrawRepoHeader(new Rect(1, 1, w - 2, h - 2));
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
                _stylePanelRect = new Rect(825, 300, 255, 192);
                _stylePanelCollapsed = false;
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
            DrawCardFrame(_col2Rect, "\u0418\u0433\u0440\u043E\u043A", ref _col2Collapsed, out bool close);
            if (close) _isOpen = false;
            if (!_col2Collapsed)
            {
                float w = _col2Rect.width;
                _col2Tab = DrawSubTabs(38f, w, _col2Tab, "Персонаж", "\u0414\u0432\u0438\u0436\u0435\u043D\u0438\u0435 \u0438 \u043A\u0430\u043C\u0435\u0440\u0430");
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
                    if (DrawStyledButton(new Rect(14, 258, w - 28, 28), "Обновить список лута для спавна"))
                    {
                        RefreshSpawnPrefabsList();
                        PushToast("Спавнер", $"Найдено префабов: {_spawnPrefabs.Count}", true);
                    }
                    DrawSectionHeader(294, w, "Экономика и телепорт");
                    if (DrawActionRow(312, w, "Добавить +10 000$", "add_money"))
                        RunAddMoney(10000);
                    if (DrawActionRow(342, w, "Подрыв всех гранат", "grenade_boom"))
                        RunGrenadeBoom();
                    if (DrawActionRow(372, w, "Телепорт в лобби", "tp_lobby"))
                        RunTPLobby();
                }
            }
            GUI.DragWindow(new Rect(0, 0, _col3Rect.width, 32));
        }
        private void DrawCol4Media(int id)
        {
            DrawCardFrame(_col4Rect, "\u041C\u0435\u0434\u0438\u0430", ref _col4Collapsed, out bool close);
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
                if (DrawRepoMediaButton(new Rect(14, 142, btnW, 28), "|<<", "media_prev"))
                {
                    SendMediaKey(VK_MEDIA_PREV_TRACK);
                    PushToast("Медиа", "Предыдущий трек", true);
                }
                if (DrawRepoMediaButton(new Rect(18 + btnW, 142, btnW, 28), ">||", "media_play"))
                {
                    SendMediaKey(VK_MEDIA_PLAY_PAUSE);
                    PushToast("Медиа", "Пауза / Воспроизведение", true);
                }
                if (DrawRepoMediaButton(new Rect(22 + btnW * 2f, 142, btnW, 28), ">>|", "media_next"))
                {
                    SendMediaKey(VK_MEDIA_NEXT_TRACK);
                    PushToast("Медиа", "Следующий трек", true);
                }
                if (DrawRepoMediaButton(new Rect(14, 174, btnW, 26), "VOL -", "media_vol_down"))
                {
                    SendMediaKey(VK_VOLUME_DOWN);
                    PushToast("Громкость", "Тише", true);
                }
                if (DrawRepoMediaButton(new Rect(18 + btnW, 174, btnW, 26), "MUTE", "media_mute"))
                {
                    SendMediaKey(VK_VOLUME_MUTE);
                    PushToast("Громкость", "Звук Вкл / Выкл", false);
                }
                if (DrawRepoMediaButton(new Rect(22 + btnW * 2f, 174, btnW, 26), "VOL +", "media_vol_up"))
                {
                    SendMediaKey(VK_VOLUME_UP);
                    PushToast("Громкость", "Громче", true);
                }

            }
            GUI.DragWindow(new Rect(0, 0, _col4Rect.width, 32));
        }

        private void DrawStylePanel(int id)
        {
            DrawCardFrame(_stylePanelRect, "\u0421\u0442\u0438\u043B\u044C",
                ref _stylePanelCollapsed, out bool close);
            if (close) _isOpen = false;
            if (!_stylePanelCollapsed)
            {
                float w = _stylePanelRect.width;
                DrawSectionHeader(42, w, "\u041E\u0444\u043E\u0440\u043C\u043B\u0435\u043D\u0438\u0435 \u043C\u0435\u043D\u044E");
                    float prevOp = _menuOpacity;
                    _menuOpacity = DrawSliderRow(62, w, "\u041D\u0435\u043F\u0440\u043E\u0437\u0440\u0430\u0447\u043D\u043E\u0441\u0442\u044C \u043E\u043A\u043E\u043D", _menuOpacity, 0.45f, 1.0f, "{0:P0}");
                    if (!Mathf.Approximately(prevOp, _menuOpacity))
                    {
                        RebuildDynamicTextures();
                    }

                    GUI.Label(new Rect(14, 96, w - 28, 16), "Цвет акцента", _styleTrackSub);
                    float cBtnW = (w - 44f) / 5f;
                    for (int i = 0; i < 5; i++)
                    {
                        Rect cRect = new Rect(14 + i * (cBtnW + 4f), 116f, cBtnW, 24f);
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

                    DrawMenuThemeButton(w);
            }
            GUI.DragWindow(new Rect(0, 0, _stylePanelRect.width, 32));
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
