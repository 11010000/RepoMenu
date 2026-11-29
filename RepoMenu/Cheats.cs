using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Photon.Pun;
using UnityEngine;

namespace RepoMenu
{
    public partial class MenuController
    {
        private void SetUnbreakableLoot(bool state)
        {
            _unbreakableLootOn = state;
            _lockedItemValues.Clear();
            RefreshSceneCache();
            MarkConfigDirty();
            PushToast("Неразбиваемый лут", _unbreakableLootOn ? "Включено" : "Выключено", _unbreakableLootOn);
        }

        private void UpdateUnbreakableLoot()
        {
            if (_valuableDollarField == null) return;
            foreach (var item in _cachedItems)
            {
                if (item == null || !item.gameObject.activeInHierarchy) continue;
                int id = item.GetInstanceID();
                float cur = GetItemDollarValue(item);

                if (!_lockedItemValues.TryGetValue(id, out float lockedVal))
                {
                    if (cur > 0f)
                    {
                        lockedVal = cur;
                        _lockedItemValues[id] = lockedVal;
                    }
                }
                else if (cur < lockedVal)
                {
                    if (_valuableDollarField.FieldType == typeof(int))
                        _valuableDollarField.SetValue(item, Mathf.RoundToInt(lockedVal));
                    else
                        _valuableDollarField.SetValue(item, lockedVal);
                }
            }
        }

        private UnityEngine.Object[] _cachedBatteries;
        private float _nextBatteryCacheTime = 0f;

        private void UpdateInfiniteBattery()
        {
            if (_itemBatteryType == null || _batteryLifeField == null) return;
            if (_cachedBatteries == null || Time.unscaledTime >= _nextBatteryCacheTime)
            {
                _cachedBatteries = UnityEngine.Object.FindObjectsByType(_itemBatteryType, FindObjectsSortMode.None);
                _nextBatteryCacheTime = Time.unscaledTime + 1.5f;
            }
            if (_cachedBatteries == null) return;

            foreach (var b in _cachedBatteries)
            {
                if (b == null) continue;
                if (_batteryLifeField.FieldType == typeof(int))
                    _batteryLifeField.SetValue(b, 6);
                else if (_batteryLifeField.FieldType == typeof(float))
                    _batteryLifeField.SetValue(b, 100f);
            }
        }


        private FieldInfo _tumbleSetTimerField;
        private FieldInfo _tumbleOverrideTimerField;
        private FieldInfo _isTumblingField;
        private MethodInfo _tumbleRequestMethod;

        private void UpdateAntiRagdoll()
        {
            var av = PlayerAvatar.instance;
            if (av == null || _tumbleField == null) return;
            var tumbleComp = _tumbleField.GetValue(av) as Component;
            if (tumbleComp == null) return;

            if (_tumbleSetTimerField == null && _tumbleRequestMethod == null)
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var tType = tumbleComp.GetType();
                _tumbleSetTimerField = tType.GetField("tumbleSetTimer", flags);
                _tumbleOverrideTimerField = tType.GetField("tumbleOverrideTimer", flags);
                _isTumblingField = tType.GetField("isTumbling", flags);
                _tumbleRequestMethod = tType.GetMethod("TumbleRequest", flags);
            }

            if (_tumbleSetTimerField != null && (float)_tumbleSetTimerField.GetValue(tumbleComp) > 0f)
                _tumbleSetTimerField.SetValue(tumbleComp, 0f);

            if (_tumbleOverrideTimerField != null && (float)_tumbleOverrideTimerField.GetValue(tumbleComp) > 0f)
                _tumbleOverrideTimerField.SetValue(tumbleComp, 0f);

            if (_isTumblingField != null && (bool)_isTumblingField.GetValue(tumbleComp))
            {
                if (_tumbleRequestMethod != null)
                    _tumbleRequestMethod.Invoke(tumbleComp, new object[] { false, false });
                else
                    _isTumblingField.SetValue(tumbleComp, false);
            }
        }

        private FieldInfo _fallTimeField;
        private FieldInfo _impactHurtTimerField;

        private void UpdateNoFallDamage()
        {
            var pc = PlayerController.instance;
            if (pc != null)
            {
                if (_fallTimeField == null)
                {
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    _fallTimeField = typeof(PlayerController).GetField("FallTime", flags)
                                  ?? typeof(PlayerController).GetField("fallTime", flags);
                }
                if (_fallTimeField != null) _fallTimeField.SetValue(pc, 0f);
                if (_fallDamageTimerField != null) _fallDamageTimerField.SetValue(pc, 0f);
            }

            var av = PlayerAvatar.instance;
            if (av != null && _tumbleField != null)
            {
                var tumbleComp = _tumbleField.GetValue(av) as Component;
                if (tumbleComp != null)
                {
                    if (_impactHurtTimerField == null)
                    {
                        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                        _impactHurtTimerField = tumbleComp.GetType().GetField("impactHurtTimer", flags);
                    }
                    if (_impactHurtTimerField != null) _impactHurtTimerField.SetValue(tumbleComp, 0f);
                }
            }
        }


        private void SetSuperJump(bool state)
        {
            _superJumpOn = state;
            MarkConfigDirty();
            PushToast("Супер-прыжок", _superJumpOn ? $"{_jumpMultiplier:F1}x" : "Стандартный", _superJumpOn);
            var pc = PlayerController.instance;
            if (pc != null && !_superJumpOn && _jumpForceField != null && _origJumpForce > 0f)
            {
                _jumpForceField.SetValue(pc, _origJumpForce);
            }
        }

        private void UpdateSuperJump()
        {
            var pc = PlayerController.instance;
            if (pc == null || _jumpForceField == null) return;
            float cur = (float)_jumpForceField.GetValue(pc);
            if (_origJumpForce < 0f && cur > 0f) _origJumpForce = cur;
            if (_origJumpForce > 0f) _jumpForceField.SetValue(pc, _origJumpForce * _jumpMultiplier);
        }

        private void SetFullbright(bool state)
        {
            _fullbrightOn = state;
            MarkConfigDirty();
            PushToast("Fullbright (Свет)", _fullbrightOn ? "Включено" : "Выключено", _fullbrightOn);
            if (!_fullbrightOn && _fullbrightLight != null)
            {
                _fullbrightLight.enabled = false;
            }
        }

        private void UpdateFullbright()
        {
            Transform target = Camera.main != null ? Camera.main.transform : PlayerController.instance?.transform;
            if (target == null) return;

            if (_fullbrightLight == null)
            {
                var go = new GameObject("RepoMenuFullbright");
                go.hideFlags = HideFlags.HideAndDontSave;
                _fullbrightLight = go.AddComponent(typeof(Light)) as Light;
                _fullbrightLight.type = LightType.Point;
                _fullbrightLight.range = 85f;
                _fullbrightLight.intensity = 1.6f;
                _fullbrightLight.color = new Color(0.95f, 0.97f, 1f);
                _fullbrightLight.shadows = LightShadows.None;
            }

            _fullbrightLight.enabled = true;
            _fullbrightLight.transform.position = target.position + Vector3.up * 0.5f;
        }

        private Camera _noFogCamera;
        private float _noFogOriginalFarClip;
        private const float NoFogFarClip = 1000f;

        private void RestoreNoFogCamera()
        {
            Camera camera = _noFogCamera;
            _noFogCamera = null;

            if (camera != null && Mathf.Approximately(camera.farClipPlane, NoFogFarClip))
                camera.farClipPlane = _noFogOriginalFarClip;
        }

        private void ApplyNoFogCamera()
        {
            Camera camera = Camera.main;
            if (_noFogCamera != camera)
                RestoreNoFogCamera();

            if (camera == null || camera.farClipPlane >= NoFogFarClip) return;

            _noFogCamera = camera;
            _noFogOriginalFarClip = camera.farClipPlane;
            camera.farClipPlane = NoFogFarClip;
        }

        private void SetNoFog(bool state)
        {
            _noFogOn = state;
            MarkConfigDirty();
            PushToast("Чёрный туман", _noFogOn ? "Отключён (ясный обзор)" : "Стандартный", _noFogOn);

            if (!_noFogOn)
                RestoreNoFogCamera();

            if (!_noFogOn && _origFogSaved)
            {
                _origFogSaved = false;
                RenderSettings.fog = _origFogEnabled;
                RenderSettings.fogDensity = _origFogDensity;
                RenderSettings.fogStartDistance = _origFogStart;
                RenderSettings.fogEndDistance = _origFogEnd;

                if (_envDirectorType != null && _envInstField != null)
                {
                    var env = _envInstField.GetValue(null);
                    if (env != null)
                    {
                        if (_fogStartField != null) _fogStartField.SetValue(env, _origFogStart);
                        if (_fogEndField != null) _fogEndField.SetValue(env, _origFogEnd);
                    }
                }
            }
        }

        private void UpdateNoFog()
        {
            if (!_origFogSaved)
            {
                _origFogEnabled = RenderSettings.fog;
                _origFogDensity = RenderSettings.fogDensity;
                _origFogStart = RenderSettings.fogStartDistance;
                _origFogEnd = RenderSettings.fogEndDistance;
                _origFogSaved = true;
            }

            RenderSettings.fog = false;
            RenderSettings.fogDensity = 0f;
            RenderSettings.fogStartDistance = 9999f;
            RenderSettings.fogEndDistance = 10000f;

            if (_envDirectorType != null && _envInstField != null)
            {
                var env = _envInstField.GetValue(null);
                if (env != null)
                {
                    if (_fogStartField != null) _fogStartField.SetValue(env, 9999f);
                    if (_fogEndField != null) _fogEndField.SetValue(env, 10000f);
                }
            }

            ApplyNoFogCamera();
        }

        private void UpdateNoShake()
        {
            if (_cameraShakeType == null) return;
            object shakeObj = _camShakeInstField != null
                ? _camShakeInstField.GetValue(null)
                : UnityEngine.Object.FindFirstObjectByType(_cameraShakeType);

            if (shakeObj != null && _shakeStrengthField != null)
            {
                _shakeStrengthField.SetValue(shakeObj, 0f);
            }
        }
        private void RefreshSpawnPrefabsList()
        {
            _spawnPrefabs.Clear();
            _spawnPrefabMap.Clear();

            var loadedObjs = Resources.FindObjectsOfTypeAll(typeof(GameObject));
            if (loadedObjs != null)
            {
                foreach (var obj in loadedObjs)
                {
                    var go = obj as GameObject;
                    if (go == null || go.scene.IsValid() || go.name.Contains("(Clone)")) continue;

                    bool isValuable = (_valuableType != null && go.GetComponent(_valuableType) != null)
                                      || go.name.StartsWith("Valuable");

                    if (isValuable)
                    {
                        string clean = go.name.Replace("Valuable - ", "").Replace("Valuable ", "").Trim();
                        if (!_spawnPrefabMap.ContainsKey(clean))
                        {
                            _spawnPrefabs.Add(clean);
                            _spawnPrefabMap[clean] = go;
                        }
                    }
                }
            }

            _spawnPrefabs.Sort();
            _selectedSpawnIdx = 0;
        }


        private void RunSpawnSelectedItem()
        {
            if (_spawnPrefabs.Count == 0)
                RefreshSpawnPrefabsList();

            string name = _spawnPrefabs.ElementAtOrDefault(_selectedSpawnIdx);
            if (string.IsNullOrEmpty(name) || !_spawnPrefabMap.TryGetValue(name, out GameObject prefab) || prefab == null)
            {
                PushToast("Спавнер", "Зайдите в матч для загрузки префабов", false);
                return;
            }

            Transform origin = PlayerController.instance != null ? PlayerController.instance.transform : Camera.main?.transform;
            if (origin == null)
            {
                PushToast("Спавнер", "Игрок не найден", false);
                return;
            }

            Vector3 spawnPos = origin.position + origin.forward * 1.8f + Vector3.up * 0.7f;
            GameObject spawned = null;

            if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
            {
                try { spawned = PhotonNetwork.InstantiateRoomObject("Valuables/" + prefab.name, spawnPos, Quaternion.identity); }
                catch { }
            }
            if (spawned == null)
            {
                spawned = UnityEngine.Object.Instantiate(prefab, spawnPos, Quaternion.identity);
            }
            if (spawned != null)
            {
                spawned.SetActive(true);
                RefreshSceneCache();
                PushToast("Заспавнено", name, true);
            }
        }
        private void RunTeleportToSpecificPlayer(PlayerAvatar target)
        {
            if (target == null) return;
            Vector3 dest = target.transform.position + Vector3.up * 0.5f - target.transform.forward * 1.2f;
            if (PlayerController.instance != null)
            {
                PlayerController.instance.transform.position = dest;
                var rb = PlayerController.instance.rb ?? (PlayerController.instance.GetComponent(typeof(Rigidbody)) as Rigidbody);
                if (rb != null)
                {
                    rb.position = dest;
                    rb.linearVelocity = Vector3.zero;
                }
            }
            if (PlayerAvatar.instance != null)
            {
                PlayerAvatar.instance.transform.position = dest;
            }
            string pName = (_playerNameField != null ? (_playerNameField.GetValue(target) as string) : null) ?? target.name;
            PushToast("Телепорт", $"К игроку: {pName}", true);
        }
        private object GetLocalCameraZoom()
        {
            if (_cameraZoomType == null) return null;
            if (_camZoomInstField != null)
            {
                var inst = _camZoomInstField.GetValue(null);
                if (inst != null) return inst;
            }
            return UnityEngine.Object.FindFirstObjectByType(_cameraZoomType);
        }
        private void SetCustomFov(bool state)
        {
            _customFovOn = state;
            MarkConfigDirty();
            PushToast("Угол обзора (FOV)", _customFovOn ? $"{_fovValue:F0}°" : "Стандартный", _customFovOn);
            if (!_customFovOn)
            {
                var cz = GetLocalCameraZoom();
                if (cz != null && _zoomDefaultField != null && _origZoomDefault > 0f)
                {
                    _zoomDefaultField.SetValue(cz, _origZoomDefault);
                    if (_zoomCurrentField != null) _zoomCurrentField.SetValue(cz, _origZoomDefault);
                }
                if (Camera.main != null && _origFov > 0f)
                {
                    Camera.main.fieldOfView = _origFov;
                }
            }
        }
        private void UpdateCustomFov()
        {
            var cz = GetLocalCameraZoom();
            if (cz != null)
            {
                if (_zoomDefaultField != null)
                {
                    object defObj = _zoomDefaultField.GetValue(cz);
                    if (defObj is float defVal && _origZoomDefault < 0f && defVal > 0f)
                        _origZoomDefault = defVal;
                    _zoomDefaultField.SetValue(cz, _fovValue);
                }
                if (_zoomCurrentField != null) _zoomCurrentField.SetValue(cz, _fovValue);
                if (_zoomPrevField != null) _zoomPrevField.SetValue(cz, _fovValue);
            }
            Camera cam = Camera.main;
            if (cam != null)
            {
                if (_origFov < 0f && cam.fieldOfView > 0f)
                    _origFov = cam.fieldOfView;
                cam.fieldOfView = _fovValue;
            }
        }
        private float _origNearClip = -1f;

        private void SetOrthoCam(bool state)
        {
            _orthoCamOn = state;
            MarkConfigDirty();
            PushToast("Ортогональная камера", _orthoCamOn ? $"Включено ({_orthoSize:F1})" : "Выключено", _orthoCamOn);
            if (!_orthoCamOn && Camera.main != null)
            {
                Camera.main.orthographic = false;
                Camera.main.nearClipPlane = _origNearClip > 0.01f ? _origNearClip : 0.1f;
                Camera.main.ResetProjectionMatrix();
            }
        }

        private void UpdateOrthoCam()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            if (_origNearClip < 0f && cam.nearClipPlane > 0.01f)
                _origNearClip = cam.nearClipPlane;

            cam.orthographic = true;
            cam.orthographicSize = _orthoSize;
            cam.nearClipPlane = _origNearClip > 0.01f ? _origNearClip : 0.1f;
        }


        private static readonly Type _navAgentType = Type.GetType("UnityEngine.AI.NavMeshAgent, UnityEngine.AIModule");

        private void SetFreezeEnemies(bool state)
        {
            _freezeEnemiesOn = state;
            _frozenEnemyPositions.Clear();
            RefreshSceneCache();
            MarkConfigDirty();
            if (_navAgentType != null)
            {
                foreach (var enemy in _cachedEnemies)
                {
                    if (enemy == null) continue;
                    Transform root = enemy.transform.parent != null ? enemy.transform.parent : enemy.transform;
                    var agent = root.GetComponentInChildren(_navAgentType) as Behaviour;
                    if (agent != null) agent.enabled = !state;
                }
            }
            PushToast("Заморозка монстров", _freezeEnemiesOn ? "Включено" : "Выключено", _freezeEnemiesOn);
        }

        private void UpdateFreezeEnemies()
        {
            foreach (var enemy in _cachedEnemies)
            {
                if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;
                Transform root = enemy.transform.parent != null ? enemy.transform.parent : enemy.transform;
                int id = root.GetInstanceID();
                if (!_frozenEnemyPositions.TryGetValue(id, out Vector3 lockPos))
                {
                    lockPos = root.position;
                    _frozenEnemyPositions[id] = lockPos;
                }
                root.position = lockPos;
                if (_navAgentType != null)
                {
                    var agent = root.GetComponentInChildren(_navAgentType) as Behaviour;
                    if (agent != null && agent.enabled) agent.enabled = false;
                }
                var rb = root.GetComponentInChildren(typeof(Rigidbody)) as Rigidbody;
                if (rb != null)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }
        }


        private void RunTeleportAllItems()
        {
            if (_valuableType == null)
            {
                PushToast("Телепорт лута", "Тип предметов не найден", false);
                return;
            }
            Transform origin = PlayerController.instance != null ? PlayerController.instance.transform : Camera.main?.transform;
            if (origin == null)
            {
                PushToast("Телепорт лута", "Игрок не найден", false);
                return;
            }
            var foundItems = UnityEngine.Object.FindObjectsByType(_valuableType, FindObjectsSortMode.None);
            if (foundItems == null || foundItems.Length == 0)
            {
                PushToast("Телепорт лута", "Ценных предметов на карте нет", false);
                return;
            }
            Vector3 basePos = origin.position + origin.forward * 2.2f + Vector3.up * 0.15f;
            int count = 0;
            foreach (var obj in foundItems)
            {
                var comp = obj as Component;
                if (comp == null || !comp.gameObject.activeInHierarchy) continue;
                float angle = count * 0.75f;
                float radius = 0.5f + (count % 6) * 0.25f;
                Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Vector3 dest = basePos + offset;
                comp.transform.position = dest;
                var rb = comp.GetComponent(typeof(Rigidbody)) as Rigidbody;
                if (rb != null)
                {
                    rb.position = dest;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.Sleep();
                }
                count++;
            }
            PushToast("Телепорт лута", $"Собрано предметов: {count}", true);
        }

        private FieldInfo _invincibleTimerField;
        private MethodInfo _invincibleSetMethod;
        private MethodInfo _healMethod;

        private void UpdateGodMode()
        {
            var av = PlayerAvatar.instance;
            if (av == null) return;

            Component healthComp = null;
            if (_playerHealthCompField != null)
                healthComp = _playerHealthCompField.GetValue(av) as Component;
            if (healthComp == null && _playerHealthType != null)
                healthComp = av.GetComponent(_playerHealthType) ?? av.GetComponentInChildren(_playerHealthType);
            if (healthComp == null) return;

            if (_invincibleTimerField == null && _invincibleSetMethod == null)
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var hType = healthComp.GetType();
                _invincibleTimerField = hType.GetField("invincibleTimer", flags);
                _invincibleSetMethod = hType.GetMethod("InvincibleSet", flags);
                _healMethod = hType.GetMethod("Heal", flags);
            }

            if (_invincibleTimerField != null)
                _invincibleTimerField.SetValue(healthComp, 1.0f);
            else if (_invincibleSetMethod != null)
                _invincibleSetMethod.Invoke(healthComp, new object[] { 1.0f });

            if (_healthField != null)
            {
                int maxHp = 100;
                if (_maxHealthField != null && _maxHealthField.GetValue(healthComp) is int mInt && mInt > 0)
                    maxHp = mInt;

                if (_healthField.GetValue(healthComp) is int curInt && curInt < maxHp)
                {
                    if (_healMethod != null)
                        _healMethod.Invoke(healthComp, new object[] { maxHp - curInt, false });
                    else
                        _healthField.SetValue(healthComp, maxHp);
                }
            }
        }

        private void SetSpeedHack(bool state)
        {
            _speedHackOn = state;
            MarkConfigDirty();
            PushToast("Быстрый бег", _speedHackOn ? $"Включено ({_speedMultiplier:F1}x)" : "Выключено", _speedHackOn);
            var pc = PlayerController.instance;
            if (pc == null) return;
            if (!_speedHackOn)
            {
                if (_moveSpeedField != null && _origMoveSpeed > 0f) _moveSpeedField.SetValue(pc, _origMoveSpeed);
                if (_sprintSpeedField != null && _origSprintSpeed > 0f) _sprintSpeedField.SetValue(pc, _origSprintSpeed);
                if (_crouchSpeedField != null && _origCrouchSpeed > 0f) _crouchSpeedField.SetValue(pc, _origCrouchSpeed);
            }
        }
        private void UpdateSpeedHack()
        {
            var pc = PlayerController.instance;
            if (pc == null) return;
            if (_moveSpeedField != null)
            {
                float cur = (float)_moveSpeedField.GetValue(pc);
                if (_origMoveSpeed < 0f && cur > 0f) _origMoveSpeed = cur;
                if (_origMoveSpeed > 0f) _moveSpeedField.SetValue(pc, _origMoveSpeed * _speedMultiplier);
            }
            if (_sprintSpeedField != null)
            {
                float cur = (float)_sprintSpeedField.GetValue(pc);
                if (_origSprintSpeed < 0f && cur > 0f) _origSprintSpeed = cur;
                if (_origSprintSpeed > 0f) _sprintSpeedField.SetValue(pc, _origSprintSpeed * _speedMultiplier);
            }
            if (_crouchSpeedField != null)
            {
                float cur = (float)_crouchSpeedField.GetValue(pc);
                if (_origCrouchSpeed < 0f && cur > 0f) _origCrouchSpeed = cur;
                if (_origCrouchSpeed > 0f) _crouchSpeedField.SetValue(pc, _origCrouchSpeed * Mathf.Max(1.2f, _speedMultiplier * 0.85f));
            }
        }
        private object GetLocalPhysGrabber()
        {
            if (_physGrabberType == null) return null;
            if (_physGrabberInstField != null)
            {
                var inst = _physGrabberInstField.GetValue(null);
                if (inst != null) return inst;
            }
            if (PlayerAvatar.instance != null)
            {
                var comp = PlayerAvatar.instance.GetComponentInChildren(_physGrabberType);
                if (comp != null) return comp;
            }
            if (PlayerController.instance != null)
            {
                var comp = PlayerController.instance.GetComponentInChildren(_physGrabberType);
                if (comp != null) return comp;
            }
            return UnityEngine.Object.FindFirstObjectByType(_physGrabberType);
        }
        private void SetSuperGrab(bool state)
        {
            _superGrabOn = state;
            MarkConfigDirty();
            PushToast("Дальний захват", _superGrabOn ? $"Включено ({_grabRangeValue:F0}м)" : "Выключено", _superGrabOn);
            if (!_superGrabOn)
            {
                var grabber = GetLocalPhysGrabber();
                if (grabber != null)
                {
                    if (_grabRangeField != null && _origGrabRange > 0f) _grabRangeField.SetValue(grabber, _origGrabRange);
                    if (_grabStrengthField != null && _origGrabStrength > 0f) _grabStrengthField.SetValue(grabber, _origGrabStrength);
                }
            }
        }
        private void UpdateSuperGrab()
        {
            var grabber = GetLocalPhysGrabber();
            if (grabber == null) return;
            if (_grabRangeField != null)
            {
                float cur = (float)_grabRangeField.GetValue(grabber);
                if (_origGrabRange < 0f && cur > 0f && cur < 15f) _origGrabRange = cur;
                _grabRangeField.SetValue(grabber, _grabRangeValue);
            }
            if (_grabStrengthField != null)
            {
                float cur = (float)_grabStrengthField.GetValue(grabber);
                if (_origGrabStrength < 0f && cur > 0f && cur < 10f) _origGrabStrength = cur;
                _grabStrengthField.SetValue(grabber, Mathf.Max(_origGrabStrength * 3f, 15f));
            }
            if (_grabForceField != null)
            {
                _grabForceField.SetValue(grabber, 25f);
            }
        }
        private void UpdateInfiniteStamina()
        {
            var pc = PlayerController.instance;
            if (pc == null) return;
            if (_sprintDrainField != null)
                _sprintDrainField.SetValue(pc, 0f);
            if (_energyCurrentField != null)
            {
                float maxEnergy = 40f;
                if (_energyStartField != null)
                {
                    object startVal = _energyStartField.GetValue(pc);
                    if (startVal is float f && f > 0f) maxEnergy = f;
                }
                _energyCurrentField.SetValue(pc, maxEnergy);
            }
        }
        private void ToggleNoclip() => SetNoclip(!_noclipOn);
        private void SetNoclip(bool state)
        {
            _noclipOn = state;
            PushToast("Полёт / Noclip", _noclipOn ? "Включено" : "Выключено", _noclipOn);
            var pc = PlayerController.instance;
            if (pc == null) return;
            var rb = pc.rb ?? (pc.GetComponent(typeof(Rigidbody)) as Rigidbody);
            if (rb != null)
            {
                rb.useGravity = !_noclipOn;
                rb.isKinematic = _noclipOn;
                if (_noclipOn)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }
        }
        private void UpdateNoclip()
        {
            var pc = PlayerController.instance;
            Transform cam = Camera.main != null ? Camera.main.transform : null;
            if (pc == null || cam == null) return;
            float speed = Input.GetKey(KeyCode.LeftShift) ? 24f : 12f;
            Vector3 moveDir = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) moveDir += cam.forward;
            if (Input.GetKey(KeyCode.S)) moveDir -= cam.forward;
            if (Input.GetKey(KeyCode.D)) moveDir += cam.right;
            if (Input.GetKey(KeyCode.A)) moveDir -= cam.right;
            if (Input.GetKey(KeyCode.Space)) moveDir += Vector3.up;
            if (Input.GetKey(KeyCode.LeftControl)) moveDir -= Vector3.up;
            if (moveDir.sqrMagnitude > 0.001f)
                pc.transform.position += moveDir.normalized * speed * Time.unscaledDeltaTime;
        }
        private void RunAddMoney(int amount)
        {
            try
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
                Type statsType = null;
                Type semiType = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (statsType == null) statsType = asm.GetType("StatsManager");
                    if (semiType == null) semiType = asm.GetType("SemiFunc");
                }
                if (semiType != null)
                {
                    var getCur = semiType.GetMethod("StatGetRunCurrency", flags);
                    var setCur = semiType.GetMethod("StatSetRunCurrency", flags);
                    if (getCur != null && setCur != null)
                    {
                        int cur = (int)getCur.Invoke(null, null);
                        setCur.Invoke(null, new object[] { cur + amount });
                        PushToast("Баланс", $"+{amount}$ (Итого: {cur + amount}$)", true);
                        return;
                    }
                }
                if (statsType != null)
                {
                    var inst = statsType.GetField("instance", flags)?.GetValue(null);
                    if (inst != null)
                    {
                        var dictField = statsType.GetField("runStats", flags);
                        var dict = dictField?.GetValue(inst) as Dictionary<string, int>;
                        if (dict != null)
                        {
                            if (dict.ContainsKey("currency")) dict["currency"] += amount;
                            else dict["currency"] = amount;
                            PushToast("Баланс", $"+{amount}$ (Итого: {dict["currency"]}$)", true);
                            return;
                        }
                    }
                }
                PushToast("Баланс", "Зайдите в матч или магазин", false);
            }
            catch
            {
                PushToast("Баланс", "Ошибка изменения баланса", false);
            }
        }
        private Component GetCarryFriendInstance()
        {
            if (_carryFriendType == null) return null;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;
            var instProp = _carryFriendType.GetProperty("Instance", flags);
            if (instProp != null) return instProp.GetValue(null) as Component;
            var objs = UnityEngine.Object.FindObjectsByType(_carryFriendType, FindObjectsSortMode.None);
            if (objs != null && objs.Length > 0) return objs.FirstOrDefault() as Component;
            return null;
        }
        private void UpdateHadsetBypass()
        {
            var inst = GetCarryFriendInstance();
            if (inst == null) return;
            if (_hostInstalledField != null) _hostInstalledField.SetValue(inst, true);
            if (_hostPromptField != null) _hostPromptField.SetValue(inst, 0f);
        }
        private void RunHadsetSit()
        {
            if (_carryFriendType == null)
            {
                PushToast("Hadset Sit", "Мод CarryFriend не найден", false);
                return;
            }
            var inst = GetCarryFriendInstance();
            var me = PlayerAvatar.instance;
            if (inst == null || me == null)
            {
                PushToast("Hadset Sit", "Объект CarryFriend не активен", false);
                return;
            }
            var pv = me.GetComponent(typeof(PhotonView)) as PhotonView;
            if (pv == null || GameDirector.instance == null)
            {
                PushToast("Hadset Sit", "Зайдите в лобби или матч", false);
                return;
            }
            PlayerAvatar nearest = null;
            float minDist = 25f;
            foreach (var p in GameDirector.instance.PlayerList)
            {
                if (p == null || p == me || p.photonView == null) continue;
                float d = Vector3.Distance(me.transform.position, p.transform.position);
                if (d < minDist) { minDist = d; nearest = p; }
            }
            if (nearest == null)
            {
                PushToast("Hadset Sit", "Рядом нет игроков (<25м)", false);
                return;
            }
            int carrierId = nearest.photonView.ViewID;
            int myId = pv.ViewID;
            _handleCarryMethod?.Invoke(inst, new object[] { carrierId, myId, 1, 1 });
            _sendEventMethod?.Invoke(inst, new object[] { carrierId, myId, 1, 1 });
            PushToast("Hadset Sit", $"Посадка на ViewID={carrierId}", true);
        }
        private void UpdatePatchShare()
        {
            if (!PhotonNetwork.InRoom) return;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            if (!_shareReflectionInited)
            {
                Type modActionsT = null, modsT = null, authT = null, capsT = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!asm.GetName().Name.Contains("SharePermissions")) continue;
                    foreach (var t in asm.GetTypes())
                    {
                        if (t.Name == "ModerationActions") modActionsT = t;
                        else if (t.Name == "Moderators") modsT = t;
                        else if (t.Name == "AuthorizedActors") authT = t;
                        else if (t.Name == "LocalCaps") capsT = t;
                        else if (t.Name == "HostCapabilities") _hostCapsType = t;
                    }
                }
                if (modActionsT != null) _localIdProp = modActionsT.GetProperty("LocalSteamId", flags);
                if (modsT != null)
                {
                    _modsInstProp = modsT.GetProperty("Instance", flags);
                    foreach (var m in modsT.GetMethods(flags))
                        if (m.Name == "AddModerator" && m.GetParameters().Length == 1) { _addModMethod = m; break; }
                }
                if (authT != null)
                {
                    foreach (var m in authT.GetMethods(flags))
                        if (m.Name == "Authorize" && m.GetParameters().Length == 2) { _authMethod = m; break; }
                }
                if (capsT != null)
                {
                    _capsCurProp = capsT.GetProperty("Current", flags);
                    _capsToldProp = capsT.GetProperty("Told", flags);
                    if (_capsCurProp != null) _allCapsVal = Enum.Parse(_capsCurProp.PropertyType, "All");
                }
                _shareReflectionInited = true;
            }
            var lp = PhotonNetwork.LocalPlayer;
            int actor = lp != null ? lp.ActorNumber : 0;
            string steamId = _localIdProp != null ? (_localIdProp.GetValue(null, null) as string) : null;
            if (actor > 0 && _authMethod != null)
                _authMethod.Invoke(null, new object[] { actor, "local_bypass_token" });
            if (!string.IsNullOrEmpty(steamId) && _addModMethod != null && _modsInstProp != null)
            {
                var inst = _modsInstProp.GetValue(null, null);
                if (inst != null) _addModMethod.Invoke(inst, new object[] { steamId });
            }
            if (_capsCurProp != null && _capsCurProp.CanWrite && _allCapsVal != null)
                _capsCurProp.SetValue(null, _allCapsVal, null);
            if (_capsToldProp != null && _capsToldProp.CanWrite)
                _capsToldProp.SetValue(null, true, null);
            if (_hostCapsType != null)
            {
                string[] hostCaps = { "PersistentBan", "AdminMenu", "TempBan", "AbsentBan", "ReviveHeal", "ReviveSpectator", "ReviveMember", "Banish", "VoiceMute", "Punish" };
                foreach (var name in hostCaps)
                {
                    var p = _hostCapsType.GetProperty(name, flags);
                    if (p != null && p.CanWrite && p.PropertyType == typeof(bool))
                        p.SetValue(null, true, null);
                }
            }
        }
        private void TogglePingZero() => SetPingZero(!_pingZeroOn);
        private void SetPingZero(bool state)
        {
            _pingZeroOn = state;
            MarkConfigDirty();
            PushToast("Нулевой пинг", _pingZeroOn ? "Включено" : "Выключено", _pingZeroOn);
            if (_pingZeroOn)
            {
                _cachedAvatars = UnityEngine.Object.FindObjectsByType(typeof(PlayerAvatar), FindObjectsSortMode.None) as PlayerAvatar[];
            }
            else
            {
                foreach (var av in _cachedAvatars)
                {
                    if (av == null) continue;
                    bool isMe = (av == PlayerAvatar.instance) || (_isLocalField != null && (bool)_isLocalField.GetValue(av));
                    if (isMe && _pingTimerField != null) _pingTimerField.SetValue(av, 0f);
                }
            }
        }
        private void UpdatePingZero()
        {
            if (_cachedAvatars == null) return;
            foreach (var av in _cachedAvatars)
            {
                if (av == null) continue;
                var pv = (av.GetComponentInParent(typeof(PhotonView)) ?? av.GetComponentInChildren(typeof(PhotonView))) as PhotonView;
                bool isMe = (av == PlayerAvatar.instance)
                || (_isLocalField != null && (bool)_isLocalField.GetValue(av))
                || (pv != null && pv.IsMine);
                if (isMe)
                {
                    if (_voicePingField != null) _voicePingField.SetValue(av, (ushort)0);
                    if (_playerPingField != null) _playerPingField.SetValue(av, 0);
                    if (_pingTimerField != null) _pingTimerField.SetValue(av, 999999999f);
                    break;
                }
            }
        }
        private void RunGrenadeBoom()
        {
            Transform origin = PlayerController.instance != null ? PlayerController.instance.transform : Camera.main?.transform;
            if (origin == null)
            {
                PushToast("Гранаты", "Игрок не найден", false);
                return;
            }
            Vector3 spawnPos = origin.position + origin.forward * 1.5f + Vector3.up * 0.5f;
            var grenades = UnityEngine.Object.FindObjectsByType(typeof(ItemGrenade), FindObjectsSortMode.None) as ItemGrenade[];
            int count = 0;
            if (grenades != null)
            {
                foreach (var g in grenades)
                {
                    if (g == null) continue;
                    g.transform.position = spawnPos;
                    var rb = g.GetComponent(typeof(Rigidbody)) as Rigidbody;
                    if (rb != null)
                    {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                    _grenadeTickStartMethod?.Invoke(g, null);
                    var toggle = g.GetComponent(typeof(ItemToggle)) as ItemToggle;
                    if (toggle != null) toggle.ToggleItem(true, -1);
                    count++;
                }
            }
            PushToast("Подрыв гранат", $"Активировано: {count}", true);
        }
        private void RunTPLobby()
        {
            var anchor = GameObject.Find("Truck") ?? GameObject.Find("Extraction Point");
            Vector3 targetPos = anchor != null
                ? anchor.transform.position + Vector3.up * 1.5f
                : new Vector3(-49.7f, 2.4f, -12.1f);

            bool teleported = false;
            if (PlayerController.instance != null)
            {
                PlayerController.instance.transform.position = targetPos;
                var rb = PlayerController.instance.rb ?? (PlayerController.instance.GetComponent(typeof(Rigidbody)) as Rigidbody);
                if (rb != null)
                {
                    rb.position = targetPos;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                teleported = true;
            }
            PlayerAvatar myAvatar = PlayerAvatar.instance;
            var avatars = UnityEngine.Object.FindObjectsByType(typeof(PlayerAvatar), FindObjectsSortMode.None) as PlayerAvatar[];
            if (avatars != null)
            {
                foreach (var av in avatars)
                {
                    if (av == null) continue;
                    var pv = av.GetComponent(typeof(PhotonView)) as PhotonView;
                    if (pv != null && pv.IsMine) { myAvatar = av; break; }
                }
            }
            if (myAvatar != null)
            {
                myAvatar.transform.position = targetPos;
                if (_clientPosField != null) _clientPosField.SetValue(myAvatar, targetPos);
                if (_clientPosCurField != null) _clientPosCurField.SetValue(myAvatar, targetPos);
                var avRb = myAvatar.GetComponent(typeof(Rigidbody)) as Rigidbody;
                if (avRb != null)
                {
                    avRb.position = targetPos;
                    avRb.linearVelocity = Vector3.zero;
                }
                teleported = true;
            }
            PushToast("Телепорт", teleported ? (anchor != null ? "Перемещён к грузовику" : "Перемещён в лобби") : "Ошибка телепорта", teleported);
        }

    }
}