$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$utf8Read  = [System.Text.UTF8Encoding]::new($false, $true)
$utf8Write = [System.Text.UTF8Encoding]::new($true)

function Read-Source([string]$name) {
    $path = Join-Path $PSScriptRoot $name
    if (-not [System.IO.File]::Exists($path)) {
        throw "Missing source: $name"
    }
    return [System.IO.File]::ReadAllText($path, $utf8Read).Replace("`r`n", "`n")
}

function Replace-One(
    [string]$text,
    [string]$pattern,
    [string]$replacement,
    [string]$label
) {
    $matchesFound = [regex]::Matches($text, $pattern)
    if ($matchesFound.Count -ne 1) {
        throw "${label}: expected 1 match, found $($matchesFound.Count)."
    }

    $m = $matchesFound[0]
    $replacement = $replacement.Replace("`r`n", "`n")
    return ($text.Substring(0, $m.Index) + $replacement +
        $text.Substring($m.Index + $m.Length))
}

function Replace-Literal(
    [string]$text,
    [string]$old,
    [string]$new,
    [string]$label
) {
    return (Replace-One $text ([regex]::Escape($old)) $new $label)
}

$ui     = Read-Source 'MenuUI.cs'
$main   = Read-Source 'Class1.cs'
$camera = Read-Source 'Cheats.cs'

# Compact bind tags. Keep the HUD visibility button independent.
$bindMethod = @'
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

'@
$ui = Replace-One $ui `
    '(?ms)^        private void DrawRepoBind\(Rect rect, string id\)\n.*?(?=^        private bool DrawRepoMediaButton\()' `
    ($bindMethod + "`n") 'Compact bind method'

$ui = Replace-Literal $ui 'width - 89, 26' 'width - 105, 26' 'Toggle label width'
$ui = Replace-Literal $ui 'width - 74, y + 2, 48, 22' 'width - 90, y + 2, 64, 22' 'Toggle bind width'
$ui = Replace-Literal $ui 'width - 81, 26' 'width - 97, 26' 'Toggle hit area'
$ui = Replace-Literal $ui 'width - 68, 26' 'width - 84, 26' 'Action label width'
$ui = Replace-Literal $ui 'width - 54, y + 2, 48, 22' 'width - 70, y + 2, 64, 22' 'Action bind width'
$ui = Replace-Literal $ui 'width - 61, 26' 'width - 77, 26' 'Action hit area'

# Separate windows; keep the original contents of the style controls.
$ui = Replace-Literal $ui `
    'private bool _col4Collapsed = false;' `
    ('private bool _col4Collapsed = false;' + "`n" +
     '        private Rect _stylePanelRect = new Rect(825, 300, 255, 192);' + "`n" +
     '        private bool _stylePanelCollapsed;') 'Style panel fields'

$ui = Replace-One $ui 'DrawCardFrame\(_col4Rect, "[^"\n]+"' `
    'DrawCardFrame(_col4Rect, "\u041C\u0435\u0434\u0438\u0430"' 'Media title'

$styleSplitPattern = '(?ms)^ {16}DrawSectionHeader\(210, w, "[^"\n]+"\);\n(?<style>.*?)^ {16}\}[^\n]*\n[ \t]*\n +GUI\.DragWindow\(new Rect\(0, 0, _col4Rect\.width, 32\)\);\n +\}'
$styleMatches = [regex]::Matches($ui, $styleSplitPattern)
if ($styleMatches.Count -ne 1) {
    throw "Media/Style split: expected 1 match, found $($styleMatches.Count)."
}

$styleBody = $styleMatches[0].Groups['style'].Value
$styleBody = Replace-Literal $styleBody 'DrawSliderRow(230, w,' 'DrawSliderRow(62, w,' 'Style opacity row'
$styleBody = Replace-Literal $styleBody 'Rect(14, 264,' 'Rect(14, 96,' 'Accent label'
$styleBody = Replace-Literal $styleBody ', 284f, cBtnW,' ', 116f, cBtnW,' 'Accent swatches'
$ui = Replace-Literal $ui 'new Rect(14f, 354f, width - 28f, 26f)' `
    'new Rect(14f, 154f, width - 28f, 26f)' 'Theme button position'

$styleStart = @'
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
'@
$styleEnd = @'
            }
            GUI.DragWindow(new Rect(0, 0, _stylePanelRect.width, 32));
        }
'@
$ui = Replace-One $ui $styleSplitPattern `
    ($styleStart + "`n" + $styleBody + $styleEnd) 'Split media and style'

$ui = Replace-Literal $ui '_col4Collapsed ? 34f : 385f' `
    '_col4Collapsed ? 34f : 214f' 'Media height'

$styleWindow = @'
            if (_col4Rect.position != prevC4.position) MarkConfigDirty();
            Rect prevStyle = _stylePanelRect;
            _stylePanelRect.height = _stylePanelCollapsed ? 34f : 192f;
            _stylePanelRect = GUI.Window(9907, _stylePanelRect, DrawStylePanel, GUIContent.none, GUIStyle.none);
            if (_stylePanelRect.position != prevStyle.position) MarkConfigDirty();
'@
$ui = Replace-Literal $ui `
    '            if (_col4Rect.position != prevC4.position) MarkConfigDirty();' `
    $styleWindow 'Draw style window'

$ui = Replace-Literal $ui '                _activeListRect = new Rect(Screen.width - 235f, 18f, 215f, 100f);' `
    ('                _stylePanelRect = new Rect(825, 300, 255, 192);' + "`n" +
     '                _stylePanelCollapsed = false;' + "`n" +
     '                _activeListRect = new Rect(Screen.width - 235f, 18f, 215f, 100f);') `
    'Reset style window'

$main = Replace-Literal $main '                lines.Add("hud_hidden=" + string.Join(",", _repoHudHidden.ToArray()));' `
    ('                lines.Add($"style_panel={_stylePanelRect.x.ToString(ic)}|{_stylePanelRect.y.ToString(ic)}|{_stylePanelCollapsed}");' + "`n" +
     '                lines.Add("hud_hidden=" + string.Join(",", _repoHudHidden.ToArray()));') `
    'Save style window'

$main = Replace-Literal $main '                        case "hud_hidden":' `
    ('                        case "style_panel": ParseWindowPos(val, ref _stylePanelRect, ref _stylePanelCollapsed); break;' + "`n" +
     '                        case "hud_hidden":') 'Load style window'

# Orthographic view: do not extend the near plane behind the camera.
$camera = Replace-Literal $camera 'cam.nearClipPlane = -50f;' `
    'cam.nearClipPlane = _origNearClip > 0.01f ? _origNearClip : 0.1f;' 'Orthographic near plane'

# Run the modal input check before the game's usual Update and bind capture.
$main = Replace-Literal $main '    public partial class MenuController : MonoBehaviour' `
    ("    [DefaultExecutionOrder(-300)]`n    public partial class MenuController : MonoBehaviour") `
    'Input update order'

$oldToggle = @'
            if (Input.GetKeyDown(KeyCode.Insert))
            {
                _isOpen = !_isOpen;
                Cursor.visible = _isOpen;
                Cursor.lockState = _isOpen ? CursorLockMode.None : CursorLockMode.Locked;
            }
'@
$main = Replace-Literal $main ($oldToggle.Replace("`r`n", "`n") + "`n") '' 'Old menu toggle'

$oldBlock = @'
            if (_isOpen)
            {
                BlockGameInput();
            }
'@
$main = Replace-Literal $main ($oldBlock.Replace("`r`n", "`n") + "`n") '' 'Late input block'

$updateStart = @'
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Insert))
            {
                _isOpen = !_isOpen;
                if (!_isOpen) _bindingTargetId = null;
            }
            UpdateRepoModalInput();
            if (_isOpen) BlockGameInput();
'@
$main = Replace-Literal $main "        private void Update()`n        {" $updateStart 'Early input block'

$modalMethods = @'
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

'@
$main = Replace-Literal $main '        private void BlockGameInput()' `
    ($modalMethods + "`n" + '        private void BlockGameInput()') 'Modal input methods'
$main = Replace-Literal $main "        private void OnDestroy()`n        {" `
    "        private void OnDestroy()`n        {`n            RestoreRepoModalInput();" 'Restore input on unload'

$guiEnd = @'
            GUI.color = prevColor;
            Event mouseEvent = Event.current;
            if (mouseEvent.isMouse || mouseEvent.type == EventType.ScrollWheel)
                mouseEvent.Use();
        }
        private void DrawActiveHud(
'@
$ui = Replace-Literal $ui "            GUI.color = prevColor;`n        }`n        private void DrawActiveHud(" `
    $guiEnd 'Consume remaining IMGUI mouse events'

$outDir = Join-Path ([System.IO.Path]::GetTempPath()) `
    ('RepoMenu-patched-' + [Guid]::NewGuid().ToString('N'))

try {
    [void][System.IO.Directory]::CreateDirectory($outDir)
    foreach ($entry in @{
        'Class1.cs' = $main
        'MenuUI.cs' = $ui
        'Cheats.cs' = $camera
    }.GetEnumerator()) {
        [System.IO.File]::WriteAllText(
            (Join-Path $outDir $entry.Key),
            $entry.Value.Replace("`n", "`r`n"),
            $utf8Write
        )
    }
} catch {
    if ([System.IO.Directory]::Exists($outDir)) {
        Remove-Item -LiteralPath $outDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    throw
}

Write-Host "Updated copies: $outDir" -ForegroundColor Green
