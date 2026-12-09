using UnityEngine;

namespace Snowpaw.Service
{
    /// <summary>
    /// Звук машины из ассета Vehicle_Essentials: отдельные петли холостого хода и движения,
    /// которые плавно перетекают друг в друга по скорости, плюс сигнал.
    /// Сигналим только стоящей машине, к которой игрок долго не подходит —
    /// так гость напоминает о себе, но не орёт в лицо.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarEngineAudio : MonoBehaviour
    {
        private const string ClipFolder = "CarAudio/";

        /// <summary>Порог скорости, на котором холостой ход полностью сменяется звуком движения.</summary>
        private const float DriveSpeed = 6f;

        private const float IdleVolumeParked = 0.15f;
        private const float IdleVolumeDriving = 0.20f;
        private const float DriveVolumeMax = 0.20f;
        private const float HornVolume = 0.35f;

        private const float IdlePitchParked = 0.94f;
        private const float IdlePitchDriving = 1.10f;
        private const float DrivePitchLow = 0.86f;
        private const float DrivePitchHigh = 1.34f;

        /// <summary>Сигналим, только если машина уже стоит в очереди дольше этого времени.</summary>
        private const float WaitBeforeHonk = 5f;

        /// <summary>Пауза между сигналами после первого — не частим.</summary>
        private const float HonkMinDelay = 4f;
        private const float HonkMaxDelay = 8f;

        /// <summary>Ближе этого от борта машины игрок уже подошёл — молчим, чтобы не орать в лицо.</summary>
        private const float NearPlayerDistance = 1.6f;
        private const float VerticalNearLimit = 3f;
        private const string PlayerTag = "Player";

        private TruckArrivalController driver;
        private Collider bodyCollider;
        private AudioSource idle;
        private AudioSource drive;
        private AudioSource horn;

        private float waitTimer;
        private float honkTimer;
        private bool honkTicking;

        /// <summary>Разговор с гостем уже состоялся — больше не сигналим этому водителю.</summary>
        private bool silenced;

        private static Transform cachedPlayer;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        cachedPlayer = null;
    }


        /// <summary>Вешает звук на корень машины. Безопасен при повторном вызове.</summary>
        public static CarEngineAudio Attach(Transform carRoot, string assetPath, TruckArrivalController owner)
        {
            if (carRoot == null)
            {
                return null;
            }

            CarEngineAudio audio = carRoot.GetComponent<CarEngineAudio>();
            if (audio == null)
            {
                audio = carRoot.gameObject.AddComponent<CarEngineAudio>();
            }

            audio.Setup(assetPath, owner);
            return audio;
        }

        private void Setup(string assetPath, TruckArrivalController owner)
        {
            driver = owner;
            bodyCollider = GetComponent<Collider>();

            int seed = StableHash(assetPath);
            int variant = Mathf.Abs(seed) % 2;
            int hornVariant = Mathf.Abs(seed / 7) % 2;

            // Крупные машины получают звук фургона — он ниже и тяжелее.
            bool heavy = IsHeavy(assetPath);
            string idleName = heavy ? "engine_van_idle_" + (variant + 1) : "engine_car_idle_" + (variant + 1);
            string driveName = heavy ? "engine_van_drive" : "engine_car_drive";

            idle = EnsureSource("EngineIdleAudio");
            idle.clip = Resources.Load<AudioClip>(ClipFolder + idleName);
            EnsureClipLoaded(idle.clip);
            idle.loop = true;
            idle.volume = IdleVolumeParked;
            idle.pitch = IdlePitchParked;
            Configure3D(idle, 2.5f, 45f);

            drive = EnsureSource("EngineDriveAudio");
            drive.clip = Resources.Load<AudioClip>(ClipFolder + driveName);
            EnsureClipLoaded(drive.clip);
            drive.loop = true;
            drive.volume = 0f;
            drive.pitch = DrivePitchLow;
            Configure3D(drive, 2.5f, 45f);

            if (idle.clip != null)
            {
                idle.Play();
            }

            if (drive.clip != null)
            {
                drive.Play();
                drive.volume = 0f;
            }

            horn = EnsureSource("HornAudio");
            horn.clip = Resources.Load<AudioClip>(ClipFolder + "horn_car");
            EnsureClipLoaded(horn.clip);
            horn.loop = false;
            horn.volume = HornVolume;
            horn.pitch = hornVariant == 0 ? 0.94f : 1.06f;
            Configure3D(horn, 4f, 60f);

            honkTimer = 0f;
            waitTimer = 0f;
            honkTicking = false;

            // Новая машина — сигнал снова разрешён: флаг принадлежит конкретному водителю.
            silenced = false;
        }

        private void OnDisable()
        {
            CancelInvoke(nameof(HonkSecond));
        }

        /// <summary>
        /// Гость уже поздоровался (или с ним поговорили) — сигналить больше незачем,
        /// иначе машина продолжает гудеть после диалога, пока игрок стоит рядом.
        /// </summary>
        public void SilenceHonk()
        {
            silenced = true;
            honkTicking = false;
            honkTimer = 0f;
            CancelInvoke(nameof(HonkSecond));

            if (horn != null && horn.isPlaying)
            {
                horn.Stop();
            }
        }

        private static void Configure3D(AudioSource source, float minDistance, float maxDistance)
        {
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0f;
        }

        private static bool IsHeavy(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            string path = assetPath.ToLowerInvariant();
            return path.Contains("van") || path.Contains("truck");
        }

        private AudioSource EnsureSource(string childName)
        {
            Transform child = transform.Find(childName);
            if (child == null)
            {
                GameObject go = new GameObject(childName);
                go.transform.SetParent(transform, false);
                child = go.transform;
            }

            AudioSource source = child.GetComponent<AudioSource>();
            if (source == null)
            {
                source = child.gameObject.AddComponent<AudioSource>();
            }

            return source;
        }

        private void Update()
        {
            if (driver == null)
            {
                return;
            }

            float speed = Mathf.Max(0f, driver.Speed);
            float driveAmount = Mathf.Clamp01(speed / DriveSpeed);

            if (idle != null)
            {
                idle.volume = Mathf.Lerp(IdleVolumeParked, IdleVolumeDriving, driveAmount);
                idle.pitch = Mathf.Lerp(IdlePitchParked, IdlePitchDriving, driveAmount);
            }

            if (drive != null)
            {
                drive.volume = DriveVolumeMax * driveAmount;
                drive.pitch = Mathf.Lerp(DrivePitchLow, DrivePitchHigh, driveAmount);
            }

            // С этим водителем уже говорили — гудок больше не нужен.
            if (silenced)
            {
                honkTicking = false;
                return;
            }

            // Сигналим стоящей машине по времени ожидания: через пять секунд после
            // остановки, потом с паузами. Раньше сигнал зависел от расстояния до игрока,
            // и машина либо молчала, пока игрок рядом, либо начинала сразу, стоило отойти.
            if (!driver.IsParked)
            {
                honkTicking = false;
                waitTimer = 0f;
                return;
            }

            waitTimer += Time.deltaTime;
            if (waitTimer < WaitBeforeHonk)
            {
                honkTicking = false;
                return;
            }

            // Игрок уже у машины — не сигналим, иначе гудок гремит прямо в ухо.
            Transform player = PlayerTransform();
            if (IsPlayerNear(player))
            {
                honkTicking = false;
                honkTimer = 0f;
                return;
            }

            if (!honkTicking)
            {
                honkTicking = true;
                honkTimer = 0f;
            }

            honkTimer -= Time.deltaTime;
            if (honkTimer > 0f)
            {
                return;
            }

            honkTimer = Random.Range(HonkMinDelay, HonkMaxDelay);
            Honk();
        }

        private bool IsPlayerNear(Transform player)
        {
            if (player == null)
            {
                return false;
            }

            if (bodyCollider == null)
            {
                bodyCollider = GetComponent<Collider>();
            }

            Bounds carBounds = bodyCollider != null
                ? bodyCollider.bounds
                : new Bounds(transform.position, Vector3.zero);
            return IsWithinNearDistance(player.position, carBounds, NearPlayerDistance, VerticalNearLimit);
        }

        public static bool IsWithinNearDistance(Vector3 playerPosition, Bounds carBounds, float nearDistance, float verticalLimit)
        {
            Vector3 center = carBounds.center;
            Vector3 size = carBounds.size;
            float dx = Mathf.Max(Mathf.Abs(playerPosition.x - center.x) - size.x * 0.5f, 0f);
            float dz = Mathf.Max(Mathf.Abs(playerPosition.z - center.z) - size.z * 0.5f, 0f);
            float flat = Mathf.Sqrt(dx * dx + dz * dz);
            float dy = Mathf.Abs(playerPosition.y - center.y);
            return flat <= nearDistance && dy <= verticalLimit;
        }

        private static void EnsureClipLoaded(AudioClip clip)
        {
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }

        /// <summary>Двойной короткий сигнал — так слышно, что это именно «подойди», а не гудок в потоке.</summary>
        private void Honk()
        {
            if (horn == null || horn.clip == null)
            {
                return;
            }

            EnsureClipLoaded(horn.clip);
            horn.Stop();
            horn.Play();
            Invoke(nameof(HonkSecond), 0.34f);
        }

        private void HonkSecond()
        {
            if (silenced || driver == null || !driver.IsParked || horn == null || horn.clip == null)
            {
                return;
            }

            horn.Play();
        }

        private static Transform PlayerTransform()
        {
            if (cachedPlayer != null && cachedPlayer.gameObject.activeInHierarchy)
            {
                return cachedPlayer;
            }

            GameObject tagged = GameObject.FindGameObjectWithTag(PlayerTag);
            if (tagged != null && tagged.activeInHierarchy)
            {
                cachedPlayer = tagged.transform;
                return cachedPlayer;
            }

            GameObject player = GameObject.Find("PlayerCapsule");
            if (player != null && player.activeInHierarchy)
            {
                cachedPlayer = player.transform;
                return cachedPlayer;
            }

            Camera main = Camera.main;
            return main != null ? main.transform : null;
        }

        private static int StableHash(string text)
        {
            unchecked
            {
                int hash = 23;
                if (text != null)
                {
                    for (int i = 0; i < text.Length; i++)
                    {
                        hash = hash * 31 + text[i];
                    }
                }

                return hash;
            }
        }
    }
}
