using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EtherBreak.Options
{
    /// <summary>
    /// Esc로 여는 옵션 화면. "시스템 옵션" 섹션에서 시야각/사운드/감도를 조절한다.
    /// 씬에 미리 배치할 필요 없이 실행할 때 자동으로 만들어지며, 씬을 바꿔도 유지된다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OptionsMenu : MonoBehaviour
    {
        const float PanelWidth = 680f;
        const float PanelHeight = 520f;
        const float RowLabelWidth = 160f;
        const float RowSliderWidth = 300f;

        static readonly Color PanelColor = new Color(0.07f, 0.09f, 0.12f, 0.97f);
        static readonly Color AccentColor = new Color(0.45f, 0.78f, 1f, 1f);
        static readonly Color TextColor = new Color(0.93f, 0.95f, 0.98f, 1f);
        static readonly Color MutedColor = new Color(0.58f, 0.63f, 0.71f, 1f);
        static readonly Color TrackColor = new Color(0.18f, 0.21f, 0.26f, 1f);
        static readonly Color HandleColor = new Color(0.92f, 0.95f, 1f, 1f);
        static readonly Color ButtonColor = new Color(0.16f, 0.32f, 0.48f, 1f);

        static OptionsMenu _instance;

        Font _font;
        CanvasGroup _group;
        RectTransform _panel;
        Text _fovValue;
        Text _volumeValue;
        Text _sensitivityValue;
        bool _open;
        CursorLockMode _savedLock;
        bool _savedVisible;

        readonly List<CinemachineInputAxisController> _lookControllers = new();
        readonly Dictionary<CinemachineInputAxisController, bool> _lookWasEnabled = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (_instance != null)
                return;

            var go = new GameObject("[Options]");
            DontDestroyOnLoad(go);
            go.AddComponent<OptionsMenu>();
        }

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnEnable() => SceneManager.sceneLoaded += HandleSceneLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= HandleSceneLoaded;

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        void Start()
        {
            _font = CreateFont();
            BuildUi();
            ApplyOpenState(false);
            SystemOptions.ApplyAll();
        }

        void Update()
        {
            if (EscapePressed())
                Toggle();
        }

        void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SystemOptions.ApplyAll();
            if (_open)
                DisableLookControllers();
        }

        void Toggle() => ApplyOpenState(!_open);

        void ApplyOpenState(bool open)
        {
            _open = open;

            if (_group != null)
            {
                _group.alpha = open ? 1f : 0f;
                _group.interactable = open;
                _group.blocksRaycasts = open;
            }

            if (open)
            {
                _savedLock = Cursor.lockState;
                _savedVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                DisableLookControllers();
            }
            else
            {
                Cursor.lockState = _savedLock;
                Cursor.visible = _savedVisible;
                RestoreLookControllers();
                SystemOptions.Save();
            }
        }

        void DisableLookControllers()
        {
            RefreshLookControllers();
            for (int i = 0; i < _lookControllers.Count; i++)
            {
                CinemachineInputAxisController controller = _lookControllers[i];
                if (controller == null)
                    continue;

                if (!_lookWasEnabled.ContainsKey(controller))
                    _lookWasEnabled[controller] = controller.enabled;

                controller.enabled = false;
            }
        }

        void RestoreLookControllers()
        {
            foreach (var pair in _lookWasEnabled)
            {
                if (pair.Key != null)
                    pair.Key.enabled = pair.Value;
            }

            _lookWasEnabled.Clear();
        }

        void RefreshLookControllers()
        {
            _lookControllers.Clear();
            _lookControllers.AddRange(Object.FindObjectsByType<CinemachineInputAxisController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None));
        }

        static bool EscapePressed()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
                return keyboard.escapeKey.wasPressedThisFrame;

            try
            {
                return Input.GetKeyDown(KeyCode.Escape);
            }
            catch (System.InvalidOperationException)
            {
                return false;
            }
        }

        void BuildUi()
        {
            var canvasGo = new GameObject("Options Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _group = canvasGo.AddComponent<CanvasGroup>();

            EnsureEventSystem();

            Image dim = CreateImage("Dim", canvasGo.transform, new Color(0f, 0f, 0f, 0.62f));
            Stretch(dim.rectTransform);

            _panel = CreateImage("Panel", canvasGo.transform, PanelColor).rectTransform;
            _panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            CreateText("Title", _panel, "옵션", 34, FontStyle.Bold, TextColor,
                new Vector2(32f, -24f), new Vector2(320f, 46f));
            CreateText("Section", _panel, "시스템 옵션", 21, FontStyle.Bold, AccentColor,
                new Vector2(32f, -98f), new Vector2(320f, 30f));

            Image divider = CreateImage("Divider", _panel, new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.5f));
            RectTransform dividerRect = divider.rectTransform;
            dividerRect.anchorMin = dividerRect.anchorMax = new Vector2(0f, 1f);
            dividerRect.pivot = new Vector2(0f, 1f);
            dividerRect.anchoredPosition = new Vector2(32f, -132f);
            dividerRect.sizeDelta = new Vector2(PanelWidth - 64f, 2f);

            Slider fovSlider = CreateOptionRow("시야각 (POV)", SystemOptions.MinFov, SystemOptions.MaxFov,
                SystemOptions.Fov, true, new Vector2(32f, -166f), out _fovValue);
            _fovValue.text = $"{Mathf.RoundToInt(SystemOptions.Fov)}°";
            fovSlider.onValueChanged.AddListener(value =>
            {
                SystemOptions.Fov = value;
                _fovValue.text = $"{Mathf.RoundToInt(value)}°";
            });

            Slider volumeSlider = CreateOptionRow("사운드", SystemOptions.MinVolume, SystemOptions.MaxVolume,
                SystemOptions.Volume, false, new Vector2(32f, -252f), out _volumeValue);
            _volumeValue.text = $"{Mathf.RoundToInt(SystemOptions.Volume * 100f)}%";
            volumeSlider.onValueChanged.AddListener(value =>
            {
                SystemOptions.Volume = value;
                _volumeValue.text = $"{Mathf.RoundToInt(value * 100f)}%";
            });

            Slider sensitivitySlider = CreateOptionRow("마우스 감도", SystemOptions.MinSensitivity,
                SystemOptions.MaxSensitivity, SystemOptions.Sensitivity, false,
                new Vector2(32f, -338f), out _sensitivityValue);
            _sensitivityValue.text = $"{SystemOptions.Sensitivity:0.00}x";
            sensitivitySlider.onValueChanged.AddListener(value =>
            {
                SystemOptions.Sensitivity = value;
                _sensitivityValue.text = $"{value:0.00}x";
            });

            CreateText("SaveHint", _panel, "변경 사항은 자동으로 저장됩니다.", 15, FontStyle.Normal, MutedColor,
                new Vector2(32f, -438f), new Vector2(360f, 26f));

            CreateCloseButton(new Vector2(PanelWidth - 172f, -452f));
        }

        Slider CreateOptionRow(string label, float min, float max, float value, bool wholeNumbers,
            Vector2 topLeft, out Text valueText)
        {
            CreateText("Label " + label, _panel, label, 20, FontStyle.Normal, TextColor,
                topLeft, new Vector2(RowLabelWidth, 30f));

            Slider slider = CreateSlider(_panel, new Vector2(topLeft.x + RowLabelWidth + 14f, topLeft.y - 1f),
                RowSliderWidth);
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;
            slider.value = value;

            valueText = CreateText("Value " + label, _panel, string.Empty, 20, FontStyle.Bold, AccentColor,
                new Vector2(topLeft.x + RowLabelWidth + RowSliderWidth + 30f, topLeft.y),
                new Vector2(120f, 30f));
            valueText.alignment = TextAnchor.UpperLeft;

            return slider;
        }

        Slider CreateSlider(Transform parent, Vector2 position, float width)
        {
            var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(width, 28f);

            Image background = CreateImage("Background", go.transform, TrackColor);
            RectTransform backgroundRect = background.rectTransform;
            backgroundRect.anchorMin = new Vector2(0f, 0.5f);
            backgroundRect.anchorMax = new Vector2(1f, 0.5f);
            backgroundRect.offsetMin = new Vector2(0f, -4f);
            backgroundRect.offsetMax = new Vector2(0f, 4f);

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            var fillAreaRect = (RectTransform)fillArea.transform;
            fillAreaRect.anchorMin = new Vector2(0f, 0.5f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.5f);
            fillAreaRect.offsetMin = new Vector2(0f, -4f);
            fillAreaRect.offsetMax = new Vector2(0f, 4f);

            Image fill = CreateImage("Fill", fillArea.transform, AccentColor);
            RectTransform fillRect = fill.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            fill.raycastTarget = false;

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            var handleAreaRect = (RectTransform)handleArea.transform;
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(9f, 4f);
            handleAreaRect.offsetMax = new Vector2(-9f, -4f);

            Image handle = CreateImage("Handle", handleArea.transform, HandleColor);
            RectTransform handleRect = handle.rectTransform;
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = Vector2.one;
            handleRect.sizeDelta = new Vector2(18f, 0f);

            var slider = go.GetComponent<Slider>();
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.transition = Selectable.Transition.ColorTint;
            slider.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            return slider;
        }

        Text CreateText(string name, Transform parent, string content, int size, FontStyle style, Color color,
            Vector2 position, Vector2 sizeDelta, TextAnchor alignment = TextAnchor.UpperLeft)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = sizeDelta;

            var text = go.GetComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        void CreateCloseButton(Vector2 position)
        {
            Image image = CreateImage("Close Button", _panel, ButtonColor);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(140f, 44f);

            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => ApplyOpenState(false));

            CreateText("Close Label", image.transform, "닫기", 20, FontStyle.Bold, TextColor,
                Vector2.zero, new Vector2(140f, 44f), TextAnchor.MiddleCenter);
        }

        static Image CreateImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null)
                return;

            var go = new GameObject("Options EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.transform.SetParent(transform, false);
            go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        static Font CreateFont()
        {
            // OS에 설치된 한글 폰트를 사용한다. 없으면 유니티 기본 폰트로 대체한다.
            string[] candidates =
            {
                "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans KR", "Noto Sans CJK KR",
                "Segoe UI", "Arial"
            };

            Font font = null;
            try
            {
                font = Font.CreateDynamicFontFromOSFont(candidates, 24);
            }
            catch (System.Exception)
            {
                // 아래 기본 폰트로 대체
            }

            return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
