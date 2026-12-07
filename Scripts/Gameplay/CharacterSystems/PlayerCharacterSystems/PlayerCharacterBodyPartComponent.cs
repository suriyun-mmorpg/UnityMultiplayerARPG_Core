using Cysharp.Threading.Tasks;
using Insthync.ManagedUpdating;
using Insthync.UnityEditorUtils;
using LiteNetLibManager;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.Serialization;

namespace MultiplayerARPG
{
    public class PlayerCharacterBodyPartComponent : BaseGameEntityComponent<BasePlayerCharacterEntity>, IManagedUpdate
    {
        [System.Serializable]
        public class MaterialPropertiesSetting
        {
            [Header("Texture")]
            public bool applyMaterialTexture = false;
            [Tooltip("Property name for main texture, usually `_BaseMap` for HDRP/URP, `_MainTex` for BRP")]
            public string materialTextureProperty = "_BaseMap";
            public Texture materialTexture = null;

            [Header("Color")]
            public bool applyMaterialColor = false;
            [Tooltip("Property name for main texture's color, usually `_BaseColor` for HDRP/URP, `_Color` for BRP")]
            public string materialColorProperty = "_BaseColor";
            public Color materialColor = Color.white;
            public bool useUpperLevelMaterialColorSetting;
        }

        [System.Serializable]
        public class MaterialGroup
        {
#if UNITY_EDITOR
            [Tooltip("Set any name for clarity; it doesn’t have to be unique and isn’t used anywhere.")]
            public string name;
#endif

            [Tooltip("Material Settings for each mesh's materials, its index is index of `MeshRenderer` -> `materials`")]
            public Material[] materials = new Material[0];
            public MaterialPropertiesSetting[] properties = new MaterialPropertiesSetting[0];
        }

        [System.Serializable]
        public class ModelColorSetting
        {
#if UNITY_EDITOR
            [Tooltip("Set any name for clarity; it doesn’t have to be unique and isn’t used anywhere.")]
            public string name;
#endif
            public bool useUpperLevelMaterialColorSetting;
            public Color materialColor = Color.white;

            [Header("Setting for model's single instantiated object setting")]
            [Tooltip("Material Settings for each mesh's materials, its index is index of `MeshRenderer` -> `materials`")]
            public Material[] materials = new Material[0];
            public MaterialPropertiesSetting[] properties = new MaterialPropertiesSetting[0];

            [Header("Setting for model's multiple instantiated object setting")]
            public MaterialGroup[] materialGroups = new MaterialGroup[0];
        }

        [System.Serializable]
        public class ColorOption
        {
            [Header("Settings for UIs")]
            public string defaultTitle = string.Empty;
            public LanguageData[] languageSpecificTitles = new LanguageData[0];
            [PreviewSprite(50)]
            public Sprite icon;
            public Color iconColor = Color.white;

            [Header("Settings for In-Game Appearances")]
            public Color materialColor = Color.white;
            [Tooltip("Color settings for each model, its index is index of `models`")]
            [FormerlySerializedAs("ModelColorSettings")]
            public ModelColorSetting[] modelColorSettings = new ModelColorSetting[0];

            public string Title
            {
                get { return Language.GetText(languageSpecificTitles, defaultTitle); }
            }
        }

        [System.Serializable]
        public class ModelOption
        {
            [Header("Settings for UIs")]
            public string defaultTitle = string.Empty;
            public LanguageData[] languageSpecificTitles = new LanguageData[0];
            [PreviewSprite(50)]
            public Sprite icon;

            [Header("Settings for In-Game Appearances")]
            public EquipmentModel[] models = new EquipmentModel[0];
            public ColorOption[] colors = new ColorOption[0];

            public string Title
            {
                get { return Language.GetText(languageSpecificTitles, defaultTitle); }
            }
        }

        public string modelSettingId;
        public string colorSettingId;
        public List<ModelOption> options = new List<ModelOption>();
        public List<PlayerCharacterBodyPartComponentOption> optionObjects = new List<PlayerCharacterBodyPartComponentOption>();
        protected int _currentModelIndex;
        protected int _currentColorIndex;
        public IEnumerable<ModelOption> ModelOptions { get => options; }
        public int MaxModelOptions { get => options.Count; }
        public IEnumerable<ColorOption> ColorOptions { get => options[_currentModelIndex].colors; }
        public int MaxColorOptions { get => options[_currentModelIndex].colors.Length; }

        private BaseCharacterModel[] _models;
        private bool _isInitialized = false;
        // The material copies this component made to colour a body part, by the renderer which wears them.
        // Unity does not free a material with the renderer which uses it, so they are destroyed here
        private readonly Dictionary<Renderer, List<Material>> _ownMaterials = new Dictionary<Renderer, List<Material>>();
        private readonly List<Renderer> _ownMaterialRenderers = new List<Renderer>();

        private bool Applying
        {
            set
            {
                if (value)
                {
                    UpdateManager.Register(this);
                }
                else
                {
                    UpdateManager.Unregister(this);
                }
            }
        }

        private void Awake()
        {
            _models = GetComponentsInChildren<BaseCharacterModel>(true);
            if (optionObjects.Count > 0)
            {
                foreach (PlayerCharacterBodyPartComponentOption optionObject in optionObjects)
                {
                    options.Add(optionObject.data);
                }
            }
        }

        private void OnEnable()
        {
            if (!_isInitialized)
            {
                _isInitialized = true;
                SetupEvents();
            }
        }

        protected override void OnDestroy()
        {
            ClearEvents();
            Applying = false;
            DestroyOwnMaterials(false);
            if (_models != null && _models.Length > 0)
            {
                for (int i = 0; i < _models.Length; ++i)
                {
                    _models[i] = null;
                }
            }
            base.OnDestroy();
        }

        public void ManagedUpdate()
        {
            ApplyModelAndColorBySavedData();
            Applying = false;
        }

        public void SetupEvents()
        {
            ClearEvents();
            for (int i = 0; i < _models.Length; ++i)
            {
                SetupCharacterModelEvents(_models[i]);
            }
#if !DISABLE_CUSTOM_CHARACTER_DATA
            Entity.onSetup += OnSetup;
            Entity.onPublicIntsOperation += OnPublicIntsOperation;
#endif
        }

        public void ClearEvents()
        {
            if (_models != null)
            {
                for (int i = 0; i < _models.Length; ++i)
                {
                    ClearCharacterModelEvents(_models[i]);
                }
            }
#if !DISABLE_CUSTOM_CHARACTER_DATA
            Entity.onSetup -= OnSetup;
            Entity.onPublicIntsOperation -= OnPublicIntsOperation;
#endif
        }

        public void SetupCharacterModelEvents(BaseCharacterModel model)
        {
            ClearCharacterModelEvents(model);
            model.onBeforeUpdateEquipmentModels += OnBeforeUpdateEquipmentModels;
        }

        public void ClearCharacterModelEvents(BaseCharacterModel model)
        {
            model.onBeforeUpdateEquipmentModels -= OnBeforeUpdateEquipmentModels;
        }

        public void ApplyModelAndColorBySavedData()
        {
#if !DISABLE_CUSTOM_CHARACTER_DATA
            ApplyModelAndColorBySavedData(Entity.PublicInts);
#endif
        }

        public void ApplyModelAndColorBySavedData(IList<CharacterDataInt32> publicInts)
        {
            _currentModelIndex = 0;
            _currentColorIndex = 0;
            byte foundCount = 0;
            int hashedModelSettingId = GetHashedModelSettingId();
            int hashedColorSettingId = GetHashedColorSettingId();
            for (int i = 0; i < publicInts.Count; ++i)
            {
                if (publicInts[i].hashedKey == hashedModelSettingId)
                {
                    _currentModelIndex = publicInts[i].value;
                    foundCount++;
                }
                if (publicInts[i].hashedKey == hashedColorSettingId)
                {
                    _currentColorIndex = publicInts[i].value;
                    foundCount++;
                }
                if (foundCount == 2)
                    break;
            }
            ApplyModelAndColorBySavedData(_currentModelIndex, _currentColorIndex);
        }

        public void ApplyModelAndColorBySavedData(int modelIndex, int colorIndex)
        {
            _currentModelIndex = modelIndex;
            _currentColorIndex = colorIndex;
            if (_currentModelIndex >= MaxModelOptions)
                _currentModelIndex = 0;
            if (_currentColorIndex >= MaxColorOptions)
                _currentColorIndex = 0;
            // Update model later
            Entity.MarkToUpdateAppearances();
        }

        /// <summary>
        /// This function should be called by server or being called in character creation only, it is not allow client to set custom data.
        /// </summary>
        /// <param name="index"></param>
        public void SetModel(int index)
        {
            if (index < 0 || index >= MaxModelOptions)
                return;
            _currentModelIndex = index;
            _currentColorIndex = 0;
            // Save to entity's `PublicInts`
            Entity.SetPublicInt32(GetHashedModelSettingId(), _currentModelIndex);
            Entity.SetPublicInt32(GetHashedColorSettingId(), _currentColorIndex);
            // Update model later
            Entity.MarkToUpdateAppearances();
        }

        public int GetModel()
        {
            return _currentModelIndex;
        }

        /// <summary>
        /// This function should be called by server or being called in character creation only, it is not allow client to set custom data.
        /// </summary>
        /// <param name="index"></param>
        public void SetColor(int index)
        {
            if (index < 0 || index >= MaxColorOptions)
                return;
            _currentColorIndex = index;
            // Save to entity's `PublicInts`
            Entity.SetPublicInt32(GetHashedModelSettingId(), _currentModelIndex);
            Entity.SetPublicInt32(GetHashedColorSettingId(), _currentColorIndex);
            // Update model later
            Entity.MarkToUpdateAppearances();
        }

        public int GetColor()
        {
            return _currentColorIndex;
        }

        private void OnBeforeUpdateEquipmentModels(
            BaseCharacterModel target,
            CancellationTokenSource cancellationTokenSource,
            Dictionary<string, EquipmentModel> showingModels,
            Dictionary<string, EquipmentModel> storingModels,
            HashSet<string> unequippingSockets)
        {
            target.SetupEquippingModels(cancellationTokenSource, showingModels, storingModels, unequippingSockets, options[_currentModelIndex].models, CreateFakeEquipPosition(), CreateFakeCharacterItem(), false, 0, OnShowEquipmentModel);
        }

        private void OnSetup(BaseGameEntity target)
        {
            Applying = true;
        }

        private void OnPublicIntsOperation(LiteNetLibSyncListOp operation, int index, CharacterDataInt32 oldItem, CharacterDataInt32 newItem)
        {
            switch(operation)
            {
                case LiteNetLibSyncListOp.Set:
                case LiteNetLibSyncListOp.Dirty:
                    if (oldItem.hashedKey != newItem.hashedKey || oldItem.value != newItem.value)
                        Applying = true;
                    break;
                default:
                    Applying = true;
                    break;
            }
        }

        protected virtual void OnShowEquipmentModel(EquipmentModel model, GameObject modelObject, BaseEquipmentEntity equipmentEntity, EquipmentInstantiatedObjectGroup instantiatedObjectGroup, EquipmentContainer equipmentContainer)
        {
            // Get mesh's material to change color
            if (model == null)
                return;

            if (model.indexOfModel < 0)
            {
                Debug.LogError("Invalid index of model", this);
                return;
            }

            if (options.Count <= 0)
            {
                // No model options to select
                return;
            }

            if (_currentModelIndex >= options.Count)
            {
                Debug.LogError("Invalid index of model option", this);
                return;
            }

            ModelOption option = options[_currentModelIndex];
            if (option.colors.Length <= 0)
            {
                // No color options to select
                return;
            }

            if (_currentColorIndex >= option.colors.Length)
            {
                Debug.LogError("Invalid index of color option", this);
                return;
            }

            ColorOption colorOption = option.colors[_currentColorIndex];
            if (colorOption.modelColorSettings.Length <= 0)
            {
                // No model color setup
                return;
            }

            int indexOfModelColorSetting = model.indexOfModel;
            if (indexOfModelColorSetting >= colorOption.modelColorSettings.Length)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogError("Invalid index of model color setting, will use the latest one. This message won't be written in build to improve performance", this);
#endif
                indexOfModelColorSetting = colorOption.modelColorSettings.Length - 1;
            }

            if (indexOfModelColorSetting < 0)
            {
                Debug.LogError("Ivalid index of model color setting");
                return;
            }

            ModelColorSetting modelColorSetting = colorOption.modelColorSettings[indexOfModelColorSetting];

            if (modelObject != null && modelColorSetting.materials.Length > 0)
            {
                Color materialColor = modelColorSetting.useUpperLevelMaterialColorSetting ? colorOption.materialColor : modelColorSetting.materialColor;
                SetMaterial(modelObject, materialColor, modelColorSetting.materials, modelColorSetting.properties);
            }

            if (instantiatedObjectGroup != null && modelColorSetting.materialGroups.Length > 0)
            {
                for (int i = 0; i < instantiatedObjectGroup.instantiatedObjects.Length; ++i)
                {
                    if (i >= modelColorSetting.materialGroups.Length)
                        break;
                    Color materialColor = modelColorSetting.useUpperLevelMaterialColorSetting ? colorOption.materialColor : modelColorSetting.materialColor;
                    SetMaterial(instantiatedObjectGroup.instantiatedObjects[i], materialColor, modelColorSetting.materialGroups[i].materials, modelColorSetting.materialGroups[i].properties);
                }
            }
        }

        private void SetMaterial(GameObject modelObject, Color upperLevelColorSetting, Material[] materials, MaterialPropertiesSetting[] properties)
        {
            Renderer renderer = modelObject.GetComponentInChildren<Renderer>();
            if (renderer != null)
            {
                // The copies made for renderers which are gone, and the ones this renderer wore until now
                DestroyOwnMaterials(true);
                DestroyOwnMaterialsOf(renderer);
                // Reading `renderer.materials` copies every material of the renderer, and the copies stay in memory
                // after the renderer is destroyed, on a server until it stops. So only the materials which get
                // a texture or a colour of their own are copied, and this component keeps them to destroy them
                Material[] applyingMaterials = new Material[materials.Length];
                List<Material> ownMaterials = null;
                for (int i = 0; i < materials.Length; ++i)
                {
                    applyingMaterials[i] = materials[i];
                    if (i >= properties.Length || materials[i] == null)
                        continue;
                    MaterialPropertiesSetting property = properties[i];
                    if (!property.applyMaterialTexture && !property.applyMaterialColor)
                        continue;
                    Material ownMaterial = new Material(materials[i]);
                    if (property.applyMaterialTexture)
                        ownMaterial.SetTexture(property.materialTextureProperty, property.materialTexture);
                    if (property.applyMaterialColor)
                        ownMaterial.SetColor(property.materialColorProperty, property.useUpperLevelMaterialColorSetting ? upperLevelColorSetting : property.materialColor);
                    applyingMaterials[i] = ownMaterial;
                    if (ownMaterials == null)
                        ownMaterials = new List<Material>();
                    ownMaterials.Add(ownMaterial);
                }
                renderer.sharedMaterials = applyingMaterials;
                if (ownMaterials != null)
                {
                    _ownMaterials[renderer] = ownMaterials;
                    _ownMaterialRenderers.Add(renderer);
                }
            }
        }

        /// <summary>
        /// Destroys the material copies made for a renderer
        /// </summary>
        private void DestroyOwnMaterialsOf(Renderer renderer)
        {
            if (!_ownMaterials.TryGetValue(renderer, out List<Material> ownMaterials))
                return;
            _ownMaterials.Remove(renderer);
            _ownMaterialRenderers.Remove(renderer);
            DestroyMaterials(ownMaterials);
        }

        /// <summary>
        /// Destroys the material copies made for every renderer, or only for the renderers which were destroyed
        /// </summary>
        private void DestroyOwnMaterials(bool onlyOfDestroyedRenderers)
        {
            for (int i = _ownMaterialRenderers.Count - 1; i >= 0; --i)
            {
                Renderer renderer = _ownMaterialRenderers[i];
                if (onlyOfDestroyedRenderers && renderer != null)
                    continue;
                _ownMaterialRenderers.RemoveAt(i);
                // A destroyed renderer still finds its entry: it keeps its instance ID, which is what the dictionary compares
                if (_ownMaterials.TryGetValue(renderer, out List<Material> ownMaterials))
                {
                    _ownMaterials.Remove(renderer);
                    DestroyMaterials(ownMaterials);
                }
            }
        }

        private static void DestroyMaterials(List<Material> materials)
        {
            for (int i = 0; i < materials.Count; ++i)
            {
                if (materials[i] == null)
                    continue;
                if (Application.isPlaying)
                    Destroy(materials[i]);
                else
                    DestroyImmediate(materials[i]);
            }
        }

        public int CreateFakeItemDataId()
        {
            return string.Concat("_BODY_PART_", modelSettingId, "_", _currentModelIndex, "_", _currentColorIndex).GenerateHashId();
        }

        public string CreateFakeEquipPosition()
        {
            return string.Concat("_BODY_PART_", modelSettingId);
        }

        public CharacterItem CreateFakeCharacterItem()
        {
            return new CharacterItem()
            {
                dataId = CreateFakeItemDataId(),
                level = 1,
            };
        }

        public int GetHashedModelSettingId()
        {
            return modelSettingId.GenerateHashId();
        }

        public int GetHashedColorSettingId()
        {
            return colorSettingId.GenerateHashId();
        }
    }
}
