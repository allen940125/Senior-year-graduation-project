// using System.Collections.Generic;
// using UnityEngine;
// using Spine.Unity;
// #if UNITY_EDITOR
// using UnityEditor;
// #endif
//
// public class SimpleSpinePlayer : MonoBehaviour
// {
//     [System.Serializable]
//     public class SpinePreset
//     {
//         public string presetKey;
//         [SpineAnimation] public string animationName;
//         [SpineSkin] public string skinName;
//         public bool loop = true;
//         [Range(0f, 5f)] public float speed = 1f;
//         public Color color = Color.white;
//     }
//
//     [Header("核心元件")]
//     [SerializeField] private SkeletonAnimation skeletonAnimation;
//
//     [Header("啟動設定")]
//     [SerializeField] private bool playOnEnable = true;
//     [SerializeField] private string startPresetKey;
//
//     [Header("動畫預設清單")]
//     [SerializeField] private List<SpinePreset> presets = new List<SpinePreset>();
//
//     private Dictionary<string, SpinePreset> _presetDict;
//
//     private void Awake()
//     {
//         AutoFindComponents();
//         RebuildDictionary();
//     }
//
//     private void OnEnable()
//     {
//         if (playOnEnable && !string.IsNullOrEmpty(startPresetKey))
//         {
//             Play(startPresetKey);
//         }
//     }
//
//     public void AutoFindComponents()
//     {
//         if (skeletonAnimation == null)
//             skeletonAnimation = GetComponent<SkeletonAnimation>();
//         if (skeletonAnimation == null)
//             skeletonAnimation = GetComponentInChildren<SkeletonAnimation>();
//     }
//
//     public void RebuildDictionary()
//     {
//         _presetDict = new Dictionary<string, SpinePreset>();
//         foreach (var preset in presets)
//         {
//             if (preset == null || string.IsNullOrEmpty(preset.presetKey))
//                 continue;
//             _presetDict[preset.presetKey] = preset;
//         }
//     }
//
//     /// <summary>
//     /// 依照 Preset Key 播放（推薦給狀態機 / 按鈕事件呼叫）
//     /// </summary>
//     public void Play(string presetKey)
//     {
//         if (_presetDict == null) RebuildDictionary();
//
//         if (!_presetDict.TryGetValue(presetKey, out var preset))
//         {
//             Debug.LogWarning($"[SimpleSpinePlayer] 找不到 Preset Key: {presetKey}", this);
//             return;
//         }
//
//         PlayPreset(preset);
//     }
//
//     /// <summary>
//     /// 依照清單索引播放
//     /// </summary>
//     public void PlayByIndex(int index)
//     {
//         if (index < 0 || index >= presets.Count)
//             return;
//         PlayPreset(presets[index]);
//     }
//
//     /// <summary>
//     /// 直接播放指定參數，不走 Preset 清單
//     /// </summary>
//     public void PlayDirect(string animationName, bool loop = true, string skinName = null, float speed = 1f, Color? color = null)
//     {
//         if (skeletonAnimation == null)
//         {
//             AutoFindComponents();
//             if (skeletonAnimation == null) return;
//         }
//
//         if (!skeletonAnimation.valid)
//             skeletonAnimation.Initialize(false);
//
//         if (!string.IsNullOrEmpty(skinName))
//             SetSkin(skinName);
//
//         skeletonAnimation.timeScale = speed;
//
//         if (color.HasValue)
//             skeletonAnimation.Skeleton.SetColor(color.Value);
//
//         if (!string.IsNullOrEmpty(animationName))
//             skeletonAnimation.AnimationState.SetAnimation(0, animationName, loop);
//     }
//
//     public void PlayPreset(SpinePreset preset)
//     {
//         if (preset == null) return;
//         PlayDirect(preset.animationName, preset.loop, preset.skinName, preset.speed, preset.color);
//     }
//
//     public void SetSkin(string skinName)
//     {
//         if (skeletonAnimation == null || skeletonAnimation.Skeleton == null) return;
//         if (skeletonAnimation.Skeleton.Data.FindSkin(skinName) == null)
//         {
//             Debug.LogWarning($"[SimpleSpinePlayer] 找不到 Skin: {skinName}", this);
//             return;
//         }
//
//         skeletonAnimation.Skeleton.SetSkin(skinName);
//         skeletonAnimation.Skeleton.SetSlotsToSetupPose();
//         skeletonAnimation.AnimationState.Apply(skeletonAnimation.Skeleton);
//     }
//
//     public void SetSpeed(float speed)
//     {
//         if (skeletonAnimation != null)
//             skeletonAnimation.timeScale = speed;
//     }
//
//     public void SetColor(Color color)
//     {
//         if (skeletonAnimation != null && skeletonAnimation.Skeleton != null)
//             skeletonAnimation.Skeleton.SetColor(color);
//     }
//
//     public void Stop()
//     {
//         if (skeletonAnimation != null && skeletonAnimation.AnimationState != null)
//             skeletonAnimation.AnimationState.ClearTrack(0);
//     }
//
// #if UNITY_EDITOR
//     public SkeletonAnimation EditorSkeletonAnimation => skeletonAnimation;
//     public List<SpinePreset> EditorPresets => presets;
//
//     public void EditorAutoSetup()
//     {
//         Undo.RecordObject(this, "One-Click Spine Setup");
//         AutoFindComponents();
//
//         if (skeletonAnimation == null || skeletonAnimation.SkeletonDataAsset == null)
//         {
//             Debug.LogWarning("[SimpleSpinePlayer] 找不到 SkeletonAnimation 或其 SkeletonDataAsset。", this);
//             return;
//         }
//
//         var data = skeletonAnimation.SkeletonDataAsset.GetSkeletonData(true);
//         if (data == null)
//         {
//             Debug.LogWarning("[SimpleSpinePlayer] 無法讀取 SkeletonData。", this);
//             return;
//         }
//
//         // 建立已存在的 animation 名稱集合，避免覆蓋你手動調好的顏色/速度
//         var existing = new HashSet<string>();
//         foreach (var p in presets)
//         {
//             if (p != null && !string.IsNullOrEmpty(p.animationName))
//                 existing.Add(p.animationName);
//         }
//
//         string defaultSkin = string.IsNullOrEmpty(skeletonAnimation.initialSkinName)
//             ? (data.Skins.Count > 0 ? data.Skins.Items[0].Name : "")
//             : skeletonAnimation.initialSkinName;
//
//         int added = 0;
//         foreach (var anim in data.Animations)
//         {
//             if (existing.Contains(anim.Name)) continue;
//
//             presets.Add(new SpinePreset
//             {
//                 presetKey = anim.Name,
//                 animationName = anim.Name,
//                 skinName = defaultSkin,
//                 loop = true,
//                 speed = 1f,
//                 color = Color.white
//             });
//             added++;
//         }
//
//         if (string.IsNullOrEmpty(startPresetKey) && presets.Count > 0)
//             startPresetKey = presets[0].presetKey;
//
//         EditorUtility.SetDirty(this);
//         Debug.Log($"<color=cyan>[SimpleSpinePlayer]</color> 一鍵配置完成，新增了 {added} 個動畫 Preset。", this);
//     }
//
//     public void EditorClearPresets()
//     {
//         Undo.RecordObject(this, "Clear Spine Presets");
//         presets.Clear();
//         startPresetKey = "";
//         EditorUtility.SetDirty(this);
//     }
// #endif
// }
//
// #if UNITY_EDITOR
// [CustomEditor(typeof(SimpleSpinePlayer))]
// public class SimpleSpinePlayerEditor : Editor
// {
//     public override void OnInspectorGUI()
//     {
//         DrawDefaultInspector();
//
//         var player = (SimpleSpinePlayer)target;
//
//         EditorGUILayout.Space(10);
//         EditorGUILayout.LabelField("一鍵配置工具", EditorStyles.boldLabel);
//
//         using (new EditorGUILayout.HorizontalScope())
//         {
//             if (GUILayout.Button("一鍵抓取並產生所有動畫", GUILayout.Height(30)))
//             {
//                 player.EditorAutoSetup();
//             }
//
//             if (GUILayout.Button("清空清單", GUILayout.Width(80), GUILayout.Height(30)))
//             {
//                 player.EditorClearPresets();
//             }
//         }
//
//         if (Application.isPlaying && player.EditorPresets.Count > 0)
//         {
//             EditorGUILayout.Space(8);
//             EditorGUILayout.LabelField("執行中快速預覽", EditorStyles.boldLabel);
//             foreach (var preset in player.EditorPresets)
//             {
//                 if (GUILayout.Button($"播放：{preset.presetKey}"))
//                 {
//                     player.PlayPreset(preset);
//                 }
//             }
//         }
//     }
// }
// #endif