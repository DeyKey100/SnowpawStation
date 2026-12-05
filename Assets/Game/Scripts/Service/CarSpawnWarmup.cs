using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Snowpaw.Service
{
    /// <summary>
    /// Прогревает материалы и партиклы машин один раз при загрузке станции.
    /// Первый кадр с новой моделью компилирует варианты шейдеров (у джипа это
    /// до 280 мс), и без прогрева это выглядело как фриз при спавне машины.
    /// </summary>
    [DisallowMultipleComponent]
    public class CarSpawnWarmup : MonoBehaviour
    {
        static bool warmed;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        warmed = false;
        IsWarm = false;
    }


        /// <summary>Прогрев закончен (или не требуется) — экран загрузки может гаснуть.</summary>
        public static bool IsWarm { get; private set; }

        [SerializeField] private bool warmOnStart = true;

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void Start()
        {
            TryWarm();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TryWarm();
        }

        [ContextMenu("Прогреть машины")]
        public void WarmNow()
        {
            StartCoroutine(WarmCoroutine());
        }

        private void TryWarm()
        {
            if (!warmOnStart || warmed)
            {
                return;
            }

            if (SceneManager.GetActiveScene().name != "StationMain")
            {
                return;
            }

            warmed = true;
            StartCoroutine(WarmCoroutine());
        }

        /// <summary>
        /// Ждёт окончания прогрева — вызывается экраном загрузки, чтобы чёрный
        /// экран не гас раньше, чем компиляция шейдеров закончится.
        /// </summary>
        public static IEnumerator WaitForWarm()
        {
            float waited = 0f;
            while (!IsWarm && waited < 12f && SceneManager.GetActiveScene().name == "StationMain")
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        /// <summary>
        /// Ставит по одной машине каждой модели перед временной камерой и рисует
        /// кадр — этого достаточно, чтобы скомпилировались все варианты шейдеров.
        /// </summary>
        public static IEnumerator WarmCoroutine()
        {
            yield return null;

            if (SceneManager.GetActiveScene().name != "StationMain")
            {
                IsWarm = true;
                yield break;
            }

            var camGo = new GameObject("CarWarmupCamera");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            Camera cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 40f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = new RenderTexture(256, 192, 16);
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;

            Vector3 origin = new Vector3(4000f, -200f, 4000f);
            camGo.transform.position = origin + new Vector3(0f, 2.2f, -7f);
            camGo.transform.LookAt(origin + new Vector3(0f, 1f, 0f));

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var created = new System.Collections.Generic.List<GameObject>();
            string[] paths = NpcCarModels.VisitorPaths;

            for (int i = 0; i < paths.Length; i++)
            {
                GameObject model = NpcCarModels.Load(paths[i]);
                if (model == null)
                {
                    continue;
                }

                GameObject car = Instantiate(model);
                car.hideFlags = HideFlags.HideAndDontSave;
                car.transform.position = origin + new Vector3((i % 2) * 2.4f, 0f, (i / 2) * 6f);
                created.Add(car);

                CarWheelSpin spin = CarWheelSpin.Attach(car.transform, paths[i]);
                CarWheelSnow.Attach(car.transform, spin);

                cam.Render();
                yield return null;
            }

            for (int i = 0; i < created.Count; i++)
            {
                Destroy(created[i]);
            }

            Debug.Log("[Snowpaw Station] Прогрев моделей машин: " + watch.ElapsedMilliseconds + " мс.");

            RenderTexture rt = cam.targetTexture;
            cam.targetTexture = null;
            Destroy(camGo);
            rt.Release();
            Destroy(rt);

            IsWarm = true;
        }
    }
}
