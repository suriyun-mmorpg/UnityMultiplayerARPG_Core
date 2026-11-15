using Insthync.AddressableAssetTools;
using Insthync.DevExtension;
using Insthync.ManagedUpdating;
using UnityEngine;

namespace MultiplayerARPG
{
    public abstract partial class BasePlayerCharacterController : MonoBehaviour, IManagedUpdate, IManagedLateUpdate
    {
        public struct UsingSkillData
        {
            public AimPosition aimPosition;
            public BaseSkill skill;
            public int level;
            public int itemIndex;
            public UsingSkillData(AimPosition aimPosition, BaseSkill skill, int level, int itemIndex)
            {
                this.aimPosition = aimPosition;
                this.skill = skill;
                this.level = level;
                this.itemIndex = itemIndex;
            }

            public UsingSkillData(AimPosition aimPosition, BaseSkill skill, int level)
            {
                this.aimPosition = aimPosition;
                this.skill = skill;
                this.level = level;
                this.itemIndex = -1;
            }
        }

        public static BasePlayerCharacterController Singleton { get; protected set; }
        /// <summary>
        /// Controlled character, can use `GameInstance.PlayingCharacter` or `GameInstance.PlayingCharacterEntity` instead.
        /// </summary>
        public System.Action<BasePlayerCharacterController> onSetup;
        public System.Action<BasePlayerCharacterController> onDesetup;
        public GameInstance CurrentGameInstance { get { return GameInstance.Singleton; } }

        public BasePlayerCharacterEntity PlayingCharacterEntity
        {
            get { return GameInstance.PlayingCharacterEntity; }
            set
            {
                if (value.IsOwnerClient)
                {
                    StopChanneledSkill();
                    Desetup(GameInstance.PlayingCharacterEntity);
                    GameInstance.PlayingCharacter = value;
                    GameInstance.OpenedStorages.Clear();
                    Setup(GameInstance.PlayingCharacterEntity);
                }
            }
        }

        public abstract Camera MainCamera { get; }
        public abstract Transform MainCameraTransform { get; }

        public virtual Transform CameraTargetTransform
        {
            get { return PlayingCharacterEntity.CameraTargetTransform; }
        }

        public virtual Transform EntityTransform
        {
            get { return PlayingCharacterEntity.EntityTransform; }
        }

        public virtual Transform MovementTransform
        {
            get { return PlayingCharacterEntity.MovementTransform; }
        }

        public float StoppingDistance
        {
            get { return PlayingCharacterEntity.StoppingDistance; }
        }

        public ValueOverride<Vector3> OverrideCameraTargetOffset { get; } = new ValueOverride<Vector3>();
        public abstract Vector3 AssignedCameraTargetOffset { get; set; }
        public virtual Vector3 CameraTargetOffset
        {
            get
            {
                if (OverrideCameraTargetOffset.TryGetValue(out Vector3 overrideOffsets))
                {
                    return overrideOffsets;
                }
                return AssignedCameraTargetOffset;
            }
        }

        public ValueOverride<float> OverrideCameraZoomDistance { get; } = new ValueOverride<float>();
        public abstract float AssignedCameraZoomDistance { get; set; }
        public virtual float CameraZoomDistance
        {
            get
            {
                if (OverrideCameraZoomDistance.TryGetValue(out float value))
                {
                    return value;
                }
                return AssignedCameraZoomDistance;
            }
        }

        public ValueOverride<float> OverrideCameraFov { get; } = new ValueOverride<float>();
        public abstract float AssignedCameraFov { get; set; }
        public float CameraFov
        {
            get
            {
                if (OverrideCameraFov.TryGetValue(out float value))
                {
                    return value;
                }
                return AssignedCameraFov;
            }
        }

        public ValueOverride<float> OverrideCameraNearClipPlane { get; } = new ValueOverride<float>();
        public abstract float AssignedCameraNearClipPlane { get; set; }
        public virtual float CameraNearClipPlane
        {
            get
            {
                if (OverrideCameraNearClipPlane.TryGetValue(out float value))
                {
                    return value;
                }
                return AssignedCameraNearClipPlane;
            }
        }

        public ValueOverride<float> OverrideCameraFarClipPlane { get; } = new ValueOverride<float>();
        public abstract float AssignedCameraFarClipPlane { get; set; }
        public virtual float CameraFarClipPlane
        {
            get
            {
                if (OverrideCameraFarClipPlane.TryGetValue(out float value))
                {
                    return value;
                }
                return AssignedCameraFarClipPlane;
            }
        }

        public ValueOverride<float> OverrideCameraRotationSpeedScale { get; } = new ValueOverride<float>();
        public abstract float AssignedCameraRotationSpeedScale { get; set; }
        public float CameraRotationSpeedScale
        {
            get
            {
                if (OverrideCameraRotationSpeedScale.TryGetValue(out float value))
                {
                    return value;
                }
                return AssignedCameraRotationSpeedScale;
            }
        }

        public ValueOverride<bool> OverrideEnableWallHitSpring { get; } = new ValueOverride<bool>();
        public abstract bool AssignedEnableWallHitSpring { get; set; }
        public bool EnableWallHitSpring
        {
            get
            {
                if (OverrideEnableWallHitSpring.TryGetValue(out bool result))
                    return result;
                return AssignedEnableWallHitSpring;
            }
        }

        public BaseUISceneGameplay UISceneGameplay { get; protected set; }
        public ITargetableEntity SelectedEntity { get; protected set; }
        public BaseGameEntity SelectedGameEntity
        {
            get
            {
                if (SelectedEntity is IGameEntity castedEntity && !castedEntity.IsNull())
                    return castedEntity.Entity;
                return null;
            }
        }
        public uint SelectedGameEntityObjectId
        {
            get { return SelectedGameEntity != null ? SelectedGameEntity.ObjectId : 0; }
        }
        public ITargetableEntity TargetEntity { get; protected set; }
        public BaseGameEntity TargetGameEntity
        {
            get
            {
                if (TargetEntity is IGameEntity castedEntity)
                    return castedEntity.Entity;
                return null;
            }
        }
        public uint TargetGameEntityObjectId
        {
            get { return TargetGameEntity != null ? TargetGameEntity.ObjectId : 0; }
        }
        public BuildingEntity ConstructingBuildingEntity { get; protected set; }
        public BuildingEntity TargetBuildingEntity
        {
            get { return TargetGameEntity as BuildingEntity; }
        }
        public IBuildAimController BuildAimController { get; protected set; }
        public IAreaSkillAimController AreaSkillAimController { get; protected set; }

        protected int _buildingItemIndex = -1;
        protected UsingSkillData _queueUsingSkill;
        protected BaseSkill _heldChanneledSkill;

        protected virtual void Awake()
        {
            Singleton = this;
            this.InvokeInstanceDevExtMethods("Awake");
        }

        protected virtual void OnEnable()
        {
            UpdateManager.Register(DefaultExecutionOrders.PLAYER_CHARACTER_CONTROLLER, this);
        }

        protected virtual void OnDisable()
        {
            ReleaseVehicleController();
            StopChanneledSkill();
            UpdateManager.Unregister(DefaultExecutionOrders.PLAYER_CHARACTER_CONTROLLER, this);
        }

        /// <summary>
        /// Shared update entry point. Derived controllers implement UpdateController instead.
        /// </summary>
        public void ManagedUpdate()
        {
            _controllerUpdateFrame = -1;
            if (!isActiveAndEnabled || PlayingCharacterEntity == null || !PlayingCharacterEntity.IsOwnerClient)
            {
                ReleaseVehicleController();
                return;
            }
            _updatedCharacter = PlayingCharacterEntity;
            _updatedVehicle = PlayingCharacterEntity.PassengingVehicleEntity;
            _updatedSeat = PlayingCharacterEntity.PassengingVehicleSeatIndex;
            if (!UpdateVehicleController())
                UpdateController();
            _controllerUpdateFrame = Time.frameCount;
        }

        /// <summary>
        /// Shared late-update entry point. Derived controllers implement LateUpdateController instead.
        /// </summary>
        public void ManagedLateUpdate()
        {
            if (!isActiveAndEnabled || _controllerUpdateFrame != Time.frameCount)
                return;
            _controllerUpdateFrame = -1;
            if (_updatedCharacter == null || _updatedCharacter != PlayingCharacterEntity || !_updatedCharacter.IsOwnerClient ||
                !ReferenceEquals(_updatedVehicle, PlayingCharacterEntity.PassengingVehicleEntity) ||
                _updatedSeat != PlayingCharacterEntity.PassengingVehicleSeatIndex)
            {
                ReleaseVehicleController();
                return;
            }
            // Never switch controllers between the two phases of a frame.
            if (_usedVehicleController)
            {
                if (_updatedVehicleController != null && _updatedVehicleController == ActiveVehicleController && IsVehicleControllerContextCurrent())
                    ActiveVehicleController.TickLateUpdate(Time.deltaTime);
                else
                    ReleaseVehicleController();
                return;
            }
            LateUpdateController();
        }

        protected abstract void UpdateController();
        protected abstract void LateUpdateController();

        protected virtual void Setup(BasePlayerCharacterEntity characterEntity)
        {
            BaseUISceneGameplay tempPrefab = null;
#if !EXCLUDE_PREFAB_REFS || DISABLE_ADDRESSABLES
            tempPrefab = CurrentGameInstance.UISceneGameplayPrefab;
#endif
#if !DISABLE_ADDRESSABLES
            AssetReferenceBaseUISceneGameplay tempAddressablePrefab = CurrentGameInstance.AddressableUISceneGameplayPrefab;
#endif
            BaseUISceneGameplay loadedPrefab;
#if !DISABLE_ADDRESSABLES
            loadedPrefab = tempAddressablePrefab.GetOrLoadAssetOrUsePrefab(tempPrefab);
#else
            loadedPrefab = tempPrefab;
#endif
            if (loadedPrefab != null)
                UISceneGameplay = Instantiate(loadedPrefab);
            if (UISceneGameplay != null)
                UISceneGameplay.OnControllerSetup(characterEntity);
            if (onSetup != null)
                onSetup.Invoke(this);
        }

        protected virtual void Desetup(BasePlayerCharacterEntity characterEntity)
        {
            ReleaseVehicleController();
            if (UISceneGameplay != null)
            {
                UISceneGameplay.OnControllerDesetup(characterEntity);
                Destroy(UISceneGameplay.gameObject);
            }
            if (onDesetup != null)
                onDesetup.Invoke(this);
        }

        protected virtual void OnDestroy()
        {
            StopChanneledSkill();
            Desetup(PlayingCharacterEntity);
            if (Singleton == this)
                Singleton = null;
            this.InvokeInstanceDevExtMethods("OnDestroy");
        }

        public virtual void ConfirmBuild()
        {
            if (ConstructingBuildingEntity == null)
                return;
            if (ConstructingBuildingEntity.CanBuild())
            {
                uint parentObjectId = 0;
                if (ConstructingBuildingEntity.BuildingArea != null)
                    parentObjectId = ConstructingBuildingEntity.BuildingArea.GetEntityObjectId();
                PlayingCharacterEntity.BuildingComponent.CallCmdConstructBuilding(_buildingItemIndex, ConstructingBuildingEntity.EntityTransform.position, ConstructingBuildingEntity.EntityTransform.eulerAngles, parentObjectId);
            }
            DestroyConstructingBuilding();
        }

        public virtual void CancelBuild()
        {
            DestroyConstructingBuilding();
        }

        public virtual BuildingEntity InstantiateConstructingBuilding(BuildingEntity prefab)
        {
            ConstructingBuildingEntity = Instantiate(prefab);
            ConstructingBuildingEntity.name += "(Constructing)";
            ConstructingBuildingEntity.SetupAsBuildMode(PlayingCharacterEntity);
            ConstructingBuildingEntity.EntityTransform.parent = null;
            return ConstructingBuildingEntity;
        }

        public virtual void DestroyConstructingBuilding()
        {
            if (ConstructingBuildingEntity == null)
                return;
            Destroy(ConstructingBuildingEntity.gameObject);
            ConstructingBuildingEntity = null;
        }

        public virtual void DeselectBuilding()
        {
            TargetEntity = null;
        }

        public virtual void RepairBuilding(BuildingEntity targetBuildingEntity)
        {
            if (targetBuildingEntity == null)
                return;
            PlayingCharacterEntity.BuildingComponent.CallCmdRepairBuilding(targetBuildingEntity.ObjectId);
            DeselectBuilding();
        }

        public virtual void DestroyBuilding(BuildingEntity targetBuildingEntity)
        {
            if (targetBuildingEntity == null)
                return;
            PlayingCharacterEntity.BuildingComponent.CallCmdDestroyBuilding(targetBuildingEntity.ObjectId);
            DeselectBuilding();
        }

        public virtual void SetBuildingPassword(BuildingEntity targetBuildingEntity)
        {
            if (targetBuildingEntity == null)
                return;
            uint objectId = targetBuildingEntity.ObjectId;
            UISceneGlobal.Singleton.ShowPasswordDialog(
                LanguageManager.GetText(UITextKeys.UI_SET_BUILDING_PASSWORD.ToString()),
                LanguageManager.GetText(UITextKeys.UI_SET_BUILDING_PASSWORD_DESCRIPTION.ToString()),
                (password) =>
                {
                    PlayingCharacterEntity.BuildingComponent.CallCmdSetBuildingPassword(objectId, password);
                }, string.Empty, targetBuildingEntity.PasswordContentType, targetBuildingEntity.PasswordLength,
                LanguageManager.GetText(UITextKeys.UI_SET_BUILDING_PASSWORD.ToString()));
            DeselectBuilding();
        }

        public virtual void LockBuilding(BuildingEntity targetBuildingEntity)
        {
            if (targetBuildingEntity == null)
                return;
            PlayingCharacterEntity.BuildingComponent.CallCmdLockBuilding(targetBuildingEntity.ObjectId);
            DeselectBuilding();
        }

        public virtual void UnlockBuilding(BuildingEntity targetBuildingEntity)
        {
            if (targetBuildingEntity == null)
                return;
            PlayingCharacterEntity.BuildingComponent.CallCmdUnlockBuilding(targetBuildingEntity.ObjectId);
            DeselectBuilding();
        }

        public virtual void ActivateBuilding(BuildingEntity targetBuildingEntity)
        {
            if (targetBuildingEntity == null || !CanActivateFromCurrentSeat())
                return;
            targetBuildingEntity.OnActivate();
            DeselectBuilding();
        }

        protected void ShowConstructBuildingDialog()
        {
            if (!ConstructingBuildingEntity.CanBuild())
            {
                DestroyConstructingBuilding();
                UISceneGameplay.HideConstructBuildingDialog();
                return;
            }
            UISceneGameplay.ShowConstructBuildingDialog(ConstructingBuildingEntity);
        }

        protected void HideConstructBuildingDialog()
        {
            UISceneGameplay.HideConstructBuildingDialog();
        }

        protected void ShowCurrentBuildingDialog()
        {
            UISceneGameplay.ShowCurrentBuildingDialog(TargetBuildingEntity);
        }

        protected void HideCurrentBuildingDialog()
        {
            UISceneGameplay.HideCurrentBuildingDialog();
        }

        protected void ShowItemsContainerDialog(ItemsContainerEntity itemsContainerEntity)
        {
            UISceneGameplay.ShowItemsContainerDialog(itemsContainerEntity);
        }

        protected void HideItemsContainerDialog()
        {
            UISceneGameplay.HideItemsContainerDialog();
        }

        protected void HideNpcDialog()
        {
            UISceneGameplay.HideNpcDialog();
        }

        public void SetQueueUsingSkill(AimPosition aimPosition, BaseSkill skill, int level)
        {
            _queueUsingSkill = new UsingSkillData(aimPosition, skill, level);
        }

        public void SetQueueUsingSkill(AimPosition aimPosition, BaseSkill skill, int level, int itemIndex)
        {
            _queueUsingSkill = new UsingSkillData(aimPosition, skill, level, itemIndex);
        }

        public void ClearQueueUsingSkill()
        {
            _queueUsingSkill = new UsingSkillData(default, null, 0, -1);
        }

        public abstract bool UseHotkey(HotkeyType type, string relateId, AimPosition aimPosition);

        public virtual bool StartChanneledSkill(HotkeyType type, string relateId, AimPosition aimPosition)
        {
            if (type != HotkeyType.Skill || PlayingCharacterEntity == null)
                return false;
            int dataId = BaseGameData.MakeDataId(relateId);
            if (!GameInstance.Skills.TryGetValue(dataId, out BaseSkill skill) || !skill.IsChanneledAbility())
                return false;
            if (PlayingCharacterEntity.IndexOfSkillUsage(SkillUsageType.Skill, dataId) >= 0)
                return false;
            if (_heldChanneledSkill != null)
                StopChanneledSkill();
            if (!UseHotkey(type, relateId, aimPosition))
                return false;
            _heldChanneledSkill = skill;
            return true;
        }

        public virtual void StopChanneledSkill()
        {
            if (_heldChanneledSkill == null)
                return;
            if (_queueUsingSkill.skill == _heldChanneledSkill)
                ClearQueueUsingSkill();
            if (PlayingCharacterEntity != null && PlayingCharacterEntity.UsingSkill == _heldChanneledSkill)
                PlayingCharacterEntity.StopChannelSkill();
            _heldChanneledSkill = null;
        }

        protected bool CanActivateFromCurrentSeat()
        {
            BasePlayerCharacterEntity character = PlayingCharacterEntity;
            return character == null || character.PassengingVehicleEntity.IsNull() ||
                character.PassengingVehicleSeat == null || character.PassengingVehicleSeat.canActivate;
        }

        public bool CanActivate(IActivatableEntity entity)
        {
            return CanActivateFromCurrentSeat() && !entity.IsNull() && GameplayUtils.IsTargetInDistance(EntityTransform.position, entity.EntityTransform, entity.GetActivatableDistance()) && PlayingCharacterEntity.HasLineOfSightToActivatable(entity) && entity.CanActivate();
        }

        public bool CanHoldActivate(IHoldActivatableEntity entity)
        {
            return CanActivateFromCurrentSeat() && !entity.IsNull() && GameplayUtils.IsTargetInDistance(EntityTransform.position, entity.EntityTransform, entity.GetActivatableDistance()) && PlayingCharacterEntity.HasLineOfSightToActivatable(entity) && entity.CanHoldActivate();
        }

        public bool CanPickupActivate(IPickupActivatableEntity entity)
        {
            return PlayingCharacterEntity != null && PlayingCharacterEntity.CanPickup() && !entity.IsNull() && GameplayUtils.IsTargetInDistance(EntityTransform.position, entity.EntityTransform, entity.GetActivatableDistance()) && PlayingCharacterEntity.HasLineOfSightToActivatable(entity) && entity.CanPickupActivate();
        }

        public virtual bool ShouldShowActivateButtons()
        {
            return CanActivate(SelectedEntity as IActivatableEntity);
        }

        public virtual bool ShouldShowHoldActivateButtons()
        {
            return CanHoldActivate(SelectedEntity as IHoldActivatableEntity);
        }

        public virtual bool ShouldShowPickUpButtons()
        {
            return CanPickupActivate(SelectedEntity as IPickupActivatableEntity);
        }
    }
}
