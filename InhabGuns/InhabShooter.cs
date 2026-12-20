using GhostEnums;
using HarmonyLib;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace InhabGuns
{
    public class InhabShooter : MonoBehaviour
    {
        public float AimTime = 1f;
        public float Cooldown = 6f;
        public float MaxRange = 60f;
        public float DamagePercent = 0.8f;
        public float FocusedRangeMultiplier = 2f;
        public float FocusedIntensityMultiplier = 3f;
        private float _baseIntensity = 1f;
        private float _aimTimer;
        private float _cooldownTimer;
        private bool _aiming;
        private GhostAction.Name _lastLoggedAction = GhostAction.Name.None;

        private GhostBrain _brain;
        private GhostController _controller;
        private GhostData _data;

        public float AlertDuration = 6f;
        public bool IsAlert { get; private set; }

        private float _lastSeenTime = -999f;
        private Vector3 _lastSeenWorldPosition;
        private GhostSensors _sensors;

        public float ScanAngle = 70f;
        public float ScanSpeed = 0.9f;
        public float ScanTurnRate = 120f;
        public float ScanYaw { get; private set; }

        private float _scanPhase;
        private bool _scanning;

        public float ShotSpeed = 900f;
        public float MinSpread = 0.4f;
        public float MaxSpread = 2f;
        public float HitRadius = .8f;
        public float StillSpeed = 0.5f;
        public float StillSpreadScale = 0.7f;

        private Vector3 _playerLocalPos;
        private Vector3 _playerLocalVel;
        private bool _hasPlayerSample;

        public float ScanLingerTime = 1.5f;
        private float _lastMovingTime = -999f;

        public float FocusRate = 6f;
        public float DetectionRange = 60f;
        public float CallCooldown = 45f;
        public float PaceRadius = 4f;
        public float PaceSpeed = 2.5f;
        public float SpotRange = 4f;
        public float SpotIntensity = 3f;
        public float RayAlpha = 0.07f;

        private float _lastCallTime = -999f;
        private float _lastHelpTime = -999f;
        private Vector3 _anchorLocal;
        private bool _hasAnchor;
        private float _nextPaceTime;
        private Light _spotLight;
        private LineRenderer _ray;
        private int _lanternCullingMask;
        public float DetectDelay = 0.3f;
        private float _beamTimer;
        private bool _inBeam;
        public float ScanPitch = -3f;
        public float AimTurnRate = 240f;
        private Quaternion _baseLanternRotation;
        private Quaternion _aimRotation;
        private bool _wasAiming;
        private bool _controlling;

        public bool HideBeamWhileAiming = true;
        private bool _maskHidden;
        public float SearchAngle = 15f;
        private bool _wasConfirmed;
        private bool _searching;

        public float MinReaction = 0.15f;
        public float MaxReaction = 0.5f;
        public float VelocityWindow = 0.15f;

        private static readonly RaycastHit[] _hits = new RaycastHit[16];

        private readonly List<PlayerSample> _history = new List<PlayerSample>();
        private static readonly HashSet<string> HoldUntilDeployed = new HashSet<string> { "Hornet", "Zote", "FalseKnight", "Nosk" };
        private static GhostZone2Director _zone2Director;
        private static float _nextDirectorSearch;





        public bool HelpOnCooldown
        {
            get { return Time.time - _lastHelpTime < CallCooldown; }
        }

        public bool TryConsumeCall()
        {
            if (Time.time - _lastCallTime < CallCooldown)
            {
                return false;
            }
            _lastCallTime = Time.time;
            return true;
        }



        private void Start()
        {
            _brain = GetComponent<GhostBrain>();
            _controller = GetComponent<GhostController>();
            _sensors = GetComponent<GhostSensors>();
            _scanPhase = Random.value * Mathf.PI * 2f;

            DreamLanternController lantern = _controller.GetDreamLanternController();
            _baseIntensity = lantern.GetLight().GetIntensity();
            lantern.SetRange(lantern.GetMinRange(), lantern.GetMaxRange() * FocusedRangeMultiplier);
            _baseLanternRotation = lantern.transform.localRotation;

            CreateBeamVisuals();
        }

        private void Update()
        {
            if (_brain == null || !_brain.enabled || Locator.GetPlayerCamera() == null || Locator.GetPlayerBody() == null)
            {
                return;
            }

            SamplePlayer();

         
            UpdateDetection();

            if (_brain.GetCurrentActionName() == GhostAction.Name.CallForHelp)
            {
                _lastHelpTime = Time.time;
            }

            bool confirmed = _brain.GetThreatAwareness() == GhostData.ThreatAwareness.IntruderConfirmed;
            bool visible = confirmed && CanSeePlayer();
            LogAction(visible);

            bool tracking = confirmed && CanTrackPlayer();
            Transform playerCam = Locator.GetPlayerCamera().transform;

            if (confirmed && !_wasConfirmed)
            {
                _lastSeenTime = Time.time;
                _lastSeenWorldPosition = playerCam.position;
            }
            _wasConfirmed = confirmed;

            if (tracking || visible)
            {
                _lastSeenTime = Time.time;
                _lastSeenWorldPosition = playerCam.position;
            }

            IsAlert = confirmed && Time.time - _lastSeenTime < AlertDuration;
            bool engaged = visible || tracking;
            _searching = IsAlert && !engaged;

            if (confirmed && !IsAlert)
            {
                ForgetPlayer();
            }
            else if (tracking)
            {
                _controller.FacePlayer(TurnSpeed.MEDIUM);
            }
            else if (IsAlert)
            {
                _controller.FaceLocalPosition(_controller.WorldToLocalPosition(_lastSeenWorldPosition), TurnSpeed.MEDIUM);
            }

            UpdatePacing();

            UpdateScanning();

            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= Time.deltaTime;
            }

            if (!engaged)
            {
                if (_aiming)
                {
                    StopAiming();
                }
                return;
            }

            if (!_aiming)
            {
                StartAiming();
            }

            _controller.ChangeLanternFocus(1f, FocusRate);
            _aimTimer += Time.deltaTime;

            if (visible && _aimTimer >= AimTime && _cooldownTimer <= 0f && _controller.IsLanternFocused())
            {
                Fire();
            }
        }

      

        private void StartAiming()
        {
            _aiming = true;
            _aimTimer = 0f;
            _controller.GetDreamLanternController().GetLight().SetIntensity(_baseIntensity * FocusedIntensityMultiplier);
        }

        private void StopAiming()
        {
            _aiming = false;
            _controller.GetDreamLanternController().GetLight().SetIntensity(_baseIntensity);
        }

        private GhostData GetData()
        {
            if (_data == null)
            {
                GhostSensors sensors = GetComponent<GhostSensors>();
                _data = Traverse.Create(sensors).Field("_data").GetValue<GhostData>();
            }
            return _data;
        }

        private void LogAction(bool visible)
        {
            if (!visible)
            {
                _lastLoggedAction = GhostAction.Name.None;
                return;
            }

            GhostAction.Name current = _brain.GetCurrentActionName();
            if (current == _lastLoggedAction)
            {
                return;
            }

            _lastLoggedAction = current;
        }

        private bool CanSeePlayer()
        {
            return _inBeam;
        }

        private bool CanTrackPlayer()
        {
            GhostData data = GetData();
            if (data == null)
            {
                return false;
            }

            Transform playerCam = Locator.GetPlayerCamera().transform;
            if (Vector3.Distance(transform.position, playerCam.position) > MaxRange)
            {
                return false;
            }

            if (_sensors.CheckPositionOccluded(playerCam.position))
            {
                return false;
            }

            DreamLanternController playerLantern = Locator.GetDreamWorldController().GetPlayerLantern().GetLanternController();
            return data.sensor.isPlayerIlluminated || (playerLantern.IsHeldByPlayer() && !playerLantern.IsConcealed());
        }

        private void ForgetPlayer()
        {
            _brain.TabulaRasa();
            _controller.StopFacing();
            _controller.StopMoving();
        }

        private void PlaySound()
        {
            AudioClip clip = InhabGuns.Instance.GetFireClip();

            if (clip == null)
            {
                return;
            }

            GameObject soundObject = new GameObject("InhabShot");
            soundObject.transform.position = transform.position;
            AudioSource source = soundObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 10f;
            source.maxDistance = 150f;
            source.volume = 1f;
            source.Play();
            Destroy(soundObject, clip.length + 0.5f);
        }

        private void Fire()
        {
            _cooldownTimer = Cooldown;

            if (!CanSeePlayer() || !_hasPlayerSample)
            {
                return;
            }

            PlaySound();

            Vector3 playerWorld = Locator.GetPlayerBody().transform.position;
            float distance = Vector3.Distance(transform.position, playerWorld);
            float travelTime = distance / ShotSpeed;
            bool still;
            Vector3 predicted = PredictAim(distance, travelTime, out still);
            float spread = Mathf.Lerp(MinSpread, MaxSpread, Mathf.Clamp01(distance / MaxRange));
            if (still)
            {
                spread *= StillSpreadScale;
            }

            Vector3 error = Random.onUnitSphere * (Random.value * spread);
            Vector3 aimLocal = predicted + error;

            Vector3 muzzle = _controller.GetDreamLanternController().GetLightPosition();
            Vector3 aimWorld = _controller.LocalToWorldPosition(aimLocal);
            StartCoroutine(Tracer(muzzle, aimWorld, Mathf.Max(travelTime, 0.05f)));

            StartCoroutine(ResolveShot(aimLocal, travelTime));
        }

        private IEnumerator ResolveShot(Vector3 aimLocal, float delay)
        {
            yield return new WaitForSeconds(delay);

            if (!Locator.GetDreamWorldController().IsInDream() || PlayerState.IsDead() || Locator.GetDreamWorldController().IsExitingDream())
            {
                yield break;
            }

            Vector3 playerWorld = Locator.GetPlayerBody().transform.position;
            Vector3 currentLocal = _controller.WorldToLocalPosition(playerWorld);

            Vector3 cameraPosition = Locator.GetPlayerCamera().transform.position;

            float offset = Vector3.Distance(currentLocal, aimLocal);
            bool occluded = _sensors.CheckPositionOccluded(cameraPosition);

            if (offset > HitRadius || occluded)
            {
                yield break;
            }

            ApplyDamage();
        }

        private void ApplyDamage()
        {
            PlayerResources resources = Locator.GetPlayerBody().GetComponent<PlayerResources>();
            if (resources == null)
            {
                return;
            }

            float damage = 100f * DamagePercent;
            Traverse healthField = Traverse.Create(resources).Field("_currentHealth");
            float before = healthField.GetValue<float>();
            resources.ApplyInstantDamage(damage, InstantDamageType.Impact);
            float after = healthField.GetValue<float>();

            InhabGuns.PendingHeal += damage;
            InhabGuns.LastHitTime = Time.time;

            if (after <= 0f || InhabGuns.PendingHeal >= 100f)
            {
                InhabGuns.PendingHeal = 0f;
                Locator.GetDeathManager().KillPlayer(DeathType.Impact);
            }
        }

        private void SamplePlayer()
        {
            Vector3 local = _controller.WorldToLocalPosition(Locator.GetPlayerBody().transform.position);
            _playerLocalPos = local;
            _hasPlayerSample = true;

            PlayerSample sample = new PlayerSample();
            sample.Stamp = Time.time;
            sample.LocalPos = local;
            _history.Add(sample);

            while (_history.Count > 0 && Time.time - _history[0].Stamp > 2f)
            {
                _history.RemoveAt(0);
            }
        }

        private static bool Zone2LightsOut()
        {
            if (_zone2Director == null && Time.time >= _nextDirectorSearch)
            {
                _nextDirectorSearch = Time.time + 2f;
                _zone2Director = UnityEngine.Object.FindObjectOfType<GhostZone2Director>();
            }

            if (_zone2Director == null)
            {
                return false;
            }

            return Traverse.Create(_zone2Director).Field("_lightsProjectorExtinguished").GetValue<bool>();
        }



        private void UpdateScanning()
        {
            GhostAction.Name action = _brain.GetCurrentActionName();

            if (_controller.IsMoving())
            {
                _lastMovingTime = Time.time;
            }

            bool holdLight = HoldUntilDeployed.Contains(_brain.ghostName.ToString()) && !Zone2LightsOut();
            bool recentlyMoving = Time.time - _lastMovingTime < ScanLingerTime;
            bool hunting = _brain.GetThreatAwareness() >= GhostData.ThreatAwareness.SomeoneIsInHere && !holdLight;
            bool walking = recentlyMoving && (action == GhostAction.Name.PartyPath || action == GhostAction.Name.Guard) && !holdLight;
            bool patrolScan = !IsAlert && !_aiming && (walking || hunting);
            bool shouldScan = patrolScan || (_searching && !_aiming);

            if (shouldScan && !_scanning)
            {
                _scanning = true;
                _controller.GetDreamLanternController().GetLight().SetIntensity(_baseIntensity * FocusedIntensityMultiplier);
            }
            else if (!shouldScan && _scanning)
            {
                _scanning = false;
                if (!IsAlert && !_aiming)
                {
                    _controller.ChangeLanternFocus(0f);
                    _controller.GetDreamLanternController().GetLight().SetIntensity(_baseIntensity);
                }
            }

            if (shouldScan)
            {
                _controller.ChangeLanternFocus(1f, _searching ? FocusRate : 2f);
            }

            float angle = _searching ? SearchAngle : ScanAngle;
            float target = shouldScan ? Mathf.Sin(Time.time * ScanSpeed + _scanPhase) * angle : 0f;
            ScanYaw = Mathf.MoveTowards(ScanYaw, target, ScanTurnRate * Time.deltaTime);
        }

        private struct PlayerSample
        {
            public float Stamp;
            public Vector3 LocalPos;
        }

        private void UpdateDetection()
        {
            if (_brain.GetThreatAwareness() == GhostData.ThreatAwareness.IntruderConfirmed)
            {
                _beamTimer = 0f;
                return;
            }

            if (!PlayerInBeam())
            {
                _beamTimer = Mathf.Max(0f, _beamTimer - Time.deltaTime);
                return;
            }

            _beamTimer += Time.deltaTime;
            if (_beamTimer < DetectDelay)
            {
                return;
            }

            _beamTimer = 0f;
            InhabGuns.Instance.ModHelper.Console.WriteLine(_brain.ghostName + " light caught you");
            Traverse.Create(_brain).Field("_intruderConfirmedBySelf").SetValue(true);
            _brain.EscalateThreatAwareness(GhostData.ThreatAwareness.IntruderConfirmed);
        }

        private void UpdatePacing()
        {
            if (!IsAlert)
            {
                _hasAnchor = false;
                return;
            }

            if (!_hasAnchor)
            {
                _anchorLocal = _controller.GetLocalFeetPosition();
                _hasAnchor = true;
                _nextPaceTime = Time.time + 0.5f;
            }

            if (Time.time < _nextPaceTime)
            {
                return;
            }

            _nextPaceTime = Time.time + Random.Range(2f, 4f);
            Vector2 offset = Random.insideUnitCircle * PaceRadius;
            Vector3 target = _anchorLocal + new Vector3(offset.x, 0f, offset.y);
            Vector3 onEdge;
            _controller.GetNodeMap().FindClosestEdge(target, out onEdge);
            _controller.PathfindToLocalPosition(onEdge, PaceSpeed, 10f);
        }

        private IEnumerator Tracer(Vector3 from, Vector3 to, float duration)
        {
            GameObject tracerObject = new GameObject("InhabTracer");
            LineRenderer line = tracerObject.AddComponent<LineRenderer>();
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                line.material = new Material(shader);
            }

            line.startColor = new Color(1f, 0.85f, 0.4f, 1f);
            line.endColor = new Color(1f, 0.85f, 0.4f, 0f);
            line.startWidth = 0.05f;
            line.endWidth = 0.01f;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;

            Vector3 direction = to - from;
            float length = direction.magnitude;
            direction /= Mathf.Max(length, 0.001f);
            float tailLength = Mathf.Min(length, 10f);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                float travelled = length * (elapsed / duration);
                line.SetPosition(0, from + direction * travelled);
                line.SetPosition(1, from + direction * Mathf.Max(0f, travelled - tailLength));
                elapsed += Time.deltaTime;
                yield return null;
            }

            Destroy(tracerObject);
        }

        private bool PlayerInBeam()
        {
            DreamLanternController lantern = _controller.GetDreamLanternController();
            if (lantern.IsConcealed())
            {
                return false;
            }

            Light light = lantern.GetLight().GetLight();
            Vector3 target = Locator.GetPlayerCamera().transform.position;
            Vector3 toPlayer = target - light.transform.position;
            float range = Mathf.Min(Mathf.Max(light.range, lantern.GetMinRange()), MaxRange);

            if (toPlayer.magnitude > range)
            {
                return false;
            }

            float halfAngle = light.type == LightType.Spot ? light.spotAngle * 0.5f : 25f;
            if (Vector3.Angle(light.transform.forward, toPlayer) > halfAngle)
            {
                return false;
            }

            return !_sensors.CheckPositionOccluded(target);
        }

        private void CreateBeamVisuals()
        {
            Light lanternLight = _controller.GetDreamLanternController().GetLight().GetLight();
            _lanternCullingMask = lanternLight.cullingMask;

            GameObject spotObject = new GameObject("InhabSpot");
            _spotLight = spotObject.AddComponent<Light>();
            _spotLight.type = LightType.Point;
            _spotLight.range = SpotRange;
            _spotLight.intensity = SpotIntensity;
            _spotLight.color = lanternLight.color;
            _spotLight.shadows = LightShadows.None;
            _spotLight.enabled = false;

            GameObject rayObject = new GameObject("InhabRay");
            _ray = rayObject.AddComponent<LineRenderer>();
            rayObject.transform.SetParent(lanternLight.transform, false);
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _ray.material = new Material(shader);
            }

            Color rayColor = lanternLight.color;
            rayColor.a = RayAlpha;
            _ray.startColor = rayColor;
            _ray.endColor = rayColor;
            _ray.startWidth = 0.05f;
            _ray.endWidth = 0.9f;
            _ray.positionCount = 2;
            _ray.useWorldSpace = false;
            _ray.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ray.receiveShadows = false;
            _ray.enabled = false;
        }

     
        private bool FindBeamHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit best)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, _hits, distance, OWLayerMask.physicalMask, QueryTriggerInteraction.Ignore);
            best = default(RaycastHit);
            bool found = false;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (_hits[i].distance < bestDistance)
                {
                    bestDistance = _hits[i].distance;
                    best = _hits[i];
                    found = true;
                }
            }

            return found;
        }

        private void UpdateBeamVisuals(bool scanning, bool aiming)
        {
            if (_ray == null || _spotLight == null)
            {
                return;
            }

            Light lanternLight = _controller.GetDreamLanternController().GetLight().GetLight();
            bool hidden = aiming && HideBeamWhileAiming;
            bool beamOn = (scanning || aiming) && !hidden;

            if (hidden)
            {
                lanternLight.cullingMask = 0;
                _maskHidden = true;
                _ray.enabled = false;
                _spotLight.enabled = false;
                return;
            }

            if (!beamOn)
            {
                if (_maskHidden)
                {
                    lanternLight.cullingMask = _lanternCullingMask;
                    _maskHidden = false;
                }

                _ray.enabled = false;
                _spotLight.enabled = false;
                return;
            }

            lanternLight.cullingMask = 0;
            _maskHidden = true;

            Vector3 origin = lanternLight.transform.position;
            Vector3 direction = lanternLight.transform.forward;
            float distance = Mathf.Max(lanternLight.range, 1f);

            RaycastHit hit;
            bool hitSomething = FindBeamHit(origin, direction, distance, out hit);
            Vector3 end = hitSomething ? hit.point : origin + direction * distance;

            _ray.SetPosition(0, Vector3.zero);
            _ray.SetPosition(1, lanternLight.transform.InverseTransformPoint(end));
            _ray.enabled = true;

            _spotLight.enabled = hitSomething;
            if (hitSomething)
            {
                _spotLight.transform.position = hit.point + hit.normal * 0.4f;
            }
        }

        private void OnDestroy()
        {
            if (_spotLight != null)
            {
                Destroy(_spotLight.gameObject);
            }

            if (_ray != null)
            {
                Destroy(_ray.gameObject);
            }
        }

        private void LateUpdate()
        {
            if (_brain == null || !_brain.enabled)
            {
                _inBeam = false;
                _controlling = false;
                _wasAiming = false;
                UpdateBeamVisuals(false, false);
                return;
            }

            Transform lantern = _controller.GetDreamLanternController().transform;
            bool aimControl = _aiming && Locator.GetPlayerCamera() != null;
            bool scanControl = !aimControl && (_scanning || Mathf.Abs(ScanYaw) >= 0.01f);

            if (aimControl)
            {
                if (!_wasAiming)
                {
                    _aimRotation = lantern.rotation;
                }

                Vector3 toPlayer = Locator.GetPlayerCamera().transform.position - lantern.position;
                if (toPlayer.sqrMagnitude > 0.01f)
                {
                    Quaternion desired = Quaternion.LookRotation(toPlayer, transform.up);
                    _aimRotation = Quaternion.RotateTowards(_aimRotation, desired, AimTurnRate * Time.deltaTime);
                }

                lantern.rotation = _aimRotation;
            }
            else if (scanControl)
            {
                Vector3 up = transform.up;
                Vector3 toLast = _lastSeenWorldPosition - lantern.position;
                Vector3 direction;

                if (_searching && toLast.sqrMagnitude > 1f)
                {
                    direction = Quaternion.AngleAxis(ScanYaw, up) * toLast.normalized;
                }
                else
                {
                    Vector3 flat = Vector3.ProjectOnPlane(transform.forward, up).normalized;
                    flat = Quaternion.AngleAxis(ScanYaw, up) * flat;
                    float pitch = ScanPitch * Mathf.Deg2Rad;
                    direction = flat * Mathf.Cos(pitch) + up * Mathf.Sin(pitch);
                }

                lantern.rotation = Quaternion.LookRotation(direction, up);
            }
            else if (_controlling)
            {
                lantern.localRotation = _baseLanternRotation;
            }

            _wasAiming = aimControl;
            _controlling = aimControl || scanControl;

            _inBeam = Locator.GetPlayerCamera() != null && PlayerInBeam();
            UpdateBeamVisuals(_scanning, _aiming);
        }

        private Vector3 SampleAt(float time)
        {
            for (int i = _history.Count - 1; i >= 0; i--)
            {
                if (_history[i].Stamp <= time)
                {
                    return _history[i].LocalPos;
                }
            }

            return _history.Count > 0 ? _history[0].LocalPos : _playerLocalPos;
        }

        private Vector3 PredictAim(float distance, float travelTime, out bool still)
        {
            Vector3 nowPos = _playerLocalPos;
            Vector3 recentPos = SampleAt(Time.time - VelocityWindow);
            float currentSpeed = (nowPos - recentPos).magnitude / VelocityWindow;

            float reaction = Mathf.Lerp(MinReaction, MaxReaction, Mathf.Clamp01(distance / MaxRange));
            float observedAt = Time.time - reaction;
            Vector3 observedPos = SampleAt(observedAt);
            Vector3 earlierPos = SampleAt(observedAt - VelocityWindow);
            Vector3 velocity = (observedPos - earlierPos) / VelocityWindow;

            still = currentSpeed < StillSpeed && velocity.magnitude < StillSpeed;
            if (still)
            {
                return nowPos;
            }

            return observedPos + velocity * (reaction + travelTime);
        }
    }
}