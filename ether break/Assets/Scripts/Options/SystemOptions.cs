using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace EtherBreak.Options
{
    /// <summary>
    /// 시스템 옵션 값(시야각/사운드/감도)과 적용 로직.
    /// 값은 PlayerPrefs에 저장되고, 바뀔 때마다 활성 카메라/오디오에 즉시 반영된다.
    /// </summary>
    public static class SystemOptions
    {
        public const float MinFov = 60f;
        public const float MaxFov = 120f;
        public const float DefaultFov = 120f;

        public const float MinVolume = 0f;
        public const float MaxVolume = 1f;
        public const float DefaultVolume = 1f;

        public const float MinSensitivity = 0.2f;
        public const float MaxSensitivity = 5f;
        public const float DefaultSensitivity = 1f;

        const string FovKey = "etherbreak.options.system.fov";
        const string VolumeKey = "etherbreak.options.system.volume";
        const string SensitivityKey = "etherbreak.options.system.sensitivity";

        static bool _loaded;
        static float _fov;
        static float _volume;
        static float _sensitivity;

        // 시네머신 입력축의 원래 Gain. 감도 배율을 반복 적용해도 값이 누적되지 않게 보관한다.
        static readonly Dictionary<CinemachineInputAxisController.Reader, float> BaseGains = new();

        /// <summary>화면 시야각(도). 60~120, 기본 120.</summary>
        public static float Fov
        {
            get { EnsureLoaded(); return _fov; }
            set
            {
                EnsureLoaded();
                _fov = Mathf.Clamp(value, MinFov, MaxFov);
                PlayerPrefs.SetFloat(FovKey, _fov);
                ApplyFov();
            }
        }

        /// <summary>전체 사운드 크기(0~1).</summary>
        public static float Volume
        {
            get { EnsureLoaded(); return _volume; }
            set
            {
                EnsureLoaded();
                _volume = Mathf.Clamp(value, MinVolume, MaxVolume);
                PlayerPrefs.SetFloat(VolumeKey, _volume);
                ApplyVolume();
            }
        }

        /// <summary>마우스/카메라 감도 배율(0.2~5.0). 1이 기본.</summary>
        public static float Sensitivity
        {
            get { EnsureLoaded(); return _sensitivity; }
            set
            {
                EnsureLoaded();
                _sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
                PlayerPrefs.SetFloat(SensitivityKey, _sensitivity);
                ApplySensitivity();
            }
        }

        public static void EnsureLoaded()
        {
            if (_loaded)
                return;

            _loaded = true;
            _fov = Mathf.Clamp(PlayerPrefs.GetFloat(FovKey, DefaultFov), MinFov, MaxFov);
            _volume = Mathf.Clamp(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume), MinVolume, MaxVolume);
            _sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity),
                                       MinSensitivity, MaxSensitivity);
        }

        public static void ApplyAll()
        {
            EnsureLoaded();
            ApplyFov();
            ApplyVolume();
            ApplySensitivity();
        }

        public static void Save() => PlayerPrefs.Save();

        static void ApplyFov()
        {
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
                cameras[i].fieldOfView = _fov;

            // 시네머신 카메라는 Lens 값으로 카메라 FOV를 덮어쓰므로 함께 맞춘다.
            CinemachineCamera[] virtualCameras = Object.FindObjectsByType<CinemachineCamera>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < virtualCameras.Length; i++)
                virtualCameras[i].Lens.FieldOfView = _fov;
        }

        static void ApplyVolume()
        {
            AudioListener.volume = _volume;
        }

        static void ApplySensitivity()
        {
            CinemachineInputAxisController[] controllers = Object.FindObjectsByType<CinemachineInputAxisController>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            // 씬을 다시 열면 Reader가 새로 만들어지므로, 매번 현재 것들만 남기고 정리한다.
            var currentGains = new Dictionary<CinemachineInputAxisController.Reader, float>();

            for (int i = 0; i < controllers.Length; i++)
            {
                var list = controllers[i].Controllers;
                if (list == null)
                    continue;

                for (int j = 0; j < list.Count; j++)
                {
                    var controller = list[j];
                    var reader = controller?.Input;
                    if (reader == null)
                        continue;

                    // 줌(스크롤) 축은 감도 배율에서 제외하고 시점 회전 축에만 적용한다.
                    if (!string.IsNullOrEmpty(controller.Name) && !controller.Name.Contains("Look"))
                        continue;

                    if (!BaseGains.TryGetValue(reader, out float baseGain))
                        baseGain = reader.Gain;

                    currentGains[reader] = baseGain;
                    reader.Gain = baseGain * _sensitivity;
                }
            }

            BaseGains.Clear();
            foreach (var pair in currentGains)
                BaseGains[pair.Key] = pair.Value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ApplyOnStart() => ApplyAll();
    }
}
