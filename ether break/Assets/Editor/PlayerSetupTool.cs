using EtherBreak.Players;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EtherBreak.EditorTools
{
    /// <summary>
    /// Tools > Ether Break > Setup Player
    /// mech_rig 모델과 Idle/Walk/Run 클립으로 플레이어 프리팹을 만들고, 열린 씬의 mech_rig 자리에 배치한다.
    /// 이미 있는 컨트롤러·프리팹은 덮어쓰지 않는다. 처음부터 다시 만들려면 해당 에셋을 지우고 실행한다.
    /// </summary>
    public static class PlayerSetupTool
    {
        const string ModelPath = "Assets/3d/mech/Player/mech_rig.fbx";
        const string ClipFolder = "Assets/3d/mech/Player/Animation";
        const string ControllerPath = "Assets/3d/mech/Player/PlayerLocomotion.controller";
        const string PrefabFolder = "Assets/Prefabs";
        const string PrefabPath = PrefabFolder + "/Player.prefab";
        const float DefaultModelScale = 0.3f;

        [MenuItem("Tools/Ether Break/Setup Player")]
        static void Setup()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            AnimationClip idle = LoadClip("Idle");
            AnimationClip walk = LoadClip("Walk");
            AnimationClip run = LoadClip("Run");
            if (model == null || idle == null || walk == null || run == null)
            {
                EditorUtility.DisplayDialog("Setup Player",
                    $"모델 또는 애니메이션을 찾지 못했습니다.\n{ModelPath}\n{ClipFolder}/Idle, Walk, Run.anim", "확인");
                return;
            }

            // 이동 애니메이션은 반복 재생되어야 한다
            EnsureLoop(idle);
            EnsureLoop(walk);
            EnsureLoop(run);

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                controller = CreateLocomotionController(idle, walk, run);

            GameObject sceneModel = FindSceneModelInstance();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                float scale = sceneModel != null ? sceneModel.transform.localScale.y : DefaultModelScale;
                prefab = CreatePlayerPrefab(model, controller, scale);
            }

            GameObject player = PlaceInScene(prefab, sceneModel);

            AssetDatabase.SaveAssets();
            Selection.activeGameObject = player;
            Debug.Log($"[Setup Player] 완료: {PrefabPath}, {ControllerPath}. 씬을 저장한 뒤 Play 하세요. (WASD 이동, Shift 달리기)");
        }

        static AnimationClip LoadClip(string name) =>
            AssetDatabase.LoadAssetAtPath<AnimationClip>($"{ClipFolder}/{name}.anim");

        static void EnsureLoop(AnimationClip clip)
        {
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            if (settings.loopTime)
                return;

            Undo.RecordObject(clip, "Enable Loop Time");
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
        }

        /// <summary>Speed(m/s) 하나로 Idle → Walk → Run 을 섞는 1D 블렌드 트리.</summary>
        static AnimatorController CreateLocomotionController(AnimationClip idle, AnimationClip walk, AnimationClip run)
        {
            var speeds = new PlayerMovementSettings();
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter(PlayerAnimationDriver.SpeedParameter, AnimatorControllerParameterType.Float);

            controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = PlayerAnimationDriver.SpeedParameter;
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, speeds.WalkSpeed);
            tree.AddChild(run, speeds.RunSpeed);

            EditorUtility.SetDirty(tree);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        static GameObject FindSceneModelInstance()
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (PrefabUtility.IsAnyPrefabInstanceRoot(root) &&
                    PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) == ModelPath)
                    return root;
            }
            return null;
        }

        /// <summary>
        /// Player (CharacterController + 이동/애니메이션 스크립트, 스케일 1)
        ///  └ Model (mech_rig, 스케일 조정, Animator)
        /// 루트 스케일을 1로 두어야 캡슐 크기·이동 거리가 실제 미터와 일치한다.
        /// </summary>
        static GameObject CreatePlayerPrefab(GameObject model, RuntimeAnimatorController controller, float modelScale)
        {
            var root = new GameObject("Player");
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.name = "Model";
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one * modelScale;

                var animator = visual.GetComponent<Animator>();
                if (animator == null)
                    animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false; // 위치는 서버와 같은 이동 규칙(코드)으로만 움직인다

                var characterController = root.AddComponent<CharacterController>();
                FitCapsule(characterController, visual.transform);

                var driver = root.AddComponent<PlayerAnimationDriver>();
                SetReference(driver, "_animator", animator);

                var mover = root.AddComponent<LocalPlayerController>();
                SetReference(mover, "_visual", visual.transform);
                SetReference(mover, "_animationDriver", driver);

                if (!AssetDatabase.IsValidFolder(PrefabFolder))
                    AssetDatabase.CreateFolder("Assets", "Prefabs");
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>모델 크기에 맞춰 캡슐을 잡고, 발이 루트 원점에 오도록 모델 높이를 맞춘다.</summary>
        static void FitCapsule(CharacterController controller, Transform visual)
        {
            float height = 1.6f;
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    bounds.Encapsulate(renderers[i].bounds);

                if (bounds.size.y > 0.2f)
                {
                    height = bounds.size.y;
                    if (Mathf.Abs(bounds.min.y) > 0.01f)
                        visual.localPosition = new Vector3(0f, -bounds.min.y, 0f);
                }
            }

            controller.height = height;
            controller.radius = Mathf.Clamp(height * 0.18f, 0.2f, 0.6f);
            controller.skinWidth = controller.radius * 0.1f;
            controller.stepOffset = Mathf.Min(0.3f, height * 0.25f);
            controller.minMoveDistance = 0f;
            controller.center = new Vector3(0f, height * 0.5f + controller.skinWidth, 0f);
        }

        static GameObject PlaceInScene(GameObject prefab, GameObject sceneModel)
        {
            var existing = Object.FindAnyObjectByType<LocalPlayerController>();
            if (existing != null)
                return existing.gameObject;

            Scene scene = SceneManager.GetActiveScene();
            var player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(player, "Place Player");

            Vector3 position = Vector3.zero;
            float yaw = 0f;
            if (sceneModel != null)
            {
                // 씬에 놓여 있던 mech_rig 자리로 옮기고, 원래 오브젝트는 지운다 (Ctrl+Z로 되돌릴 수 있음)
                position = sceneModel.transform.position;
                yaw = sceneModel.transform.eulerAngles.y;
                Undo.DestroyObjectImmediate(sceneModel);
            }

            // 지형 아래에서 시작하면 캡슐이 지형을 뚫고 떨어지므로 지면 위로 올린다
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
                position.y = Mathf.Max(position.y, terrain.SampleHeight(position) + terrain.transform.position.y);

            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            EditorSceneManager.MarkSceneDirty(scene);
            return player;
        }

        static void SetReference(Object target, string fieldName, Object value)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogError($"[Setup Player] {target.GetType().Name}.{fieldName} 필드를 찾지 못했습니다.");
                return;
            }
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
