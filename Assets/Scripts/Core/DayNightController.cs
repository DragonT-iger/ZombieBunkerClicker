using UnityEngine;

namespace ZBD.Core
{
    /// <summary>
    /// 낮밤 블렌드 값을 전역 쉐이더 프로퍼티(_GlobalDayNight)로 송출하고,
    /// 프로토타입용 하늘 배경 쿼드를 생성한다.
    /// </summary>
    public sealed class DayNightController : MonoBehaviour
    {
        static readonly int GlobalDayNight = Shader.PropertyToID("_GlobalDayNight");

        float _current;
        Material _skyMaterial;

        /// <summary>현재 블렌드 (0=낮, 1=밤). 뷰 레이어의 앰비언트 틴트에 사용.</summary>
        public float CurrentBlend => _current;

        /// <summary>스프라이트에 곱할 앰비언트 색 (밤일수록 어둡고 푸르게).</summary>
        public Color Ambient =>
            Color.Lerp(Color.white, new Color(0.35f, 0.38f, 0.55f), _current);

        public void Initialize(Camera cam)
        {
            var shader = Shader.Find("ZBD/DayNightSky");
            if (shader == null)
            {
                Debug.LogError("[DayNight] ZBD/DayNightSky 쉐이더를 찾을 수 없습니다.");
                return;
            }
            _skyMaterial = new Material(shader);

            var sky = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sky.name = "SkyBackground";
            Destroy(sky.GetComponent<Collider>());
            sky.GetComponent<MeshRenderer>().sharedMaterial = _skyMaterial;

            // 카메라 시야를 가득 채우도록 배치
            float height = cam.orthographicSize * 2f;
            float width = height * cam.aspect;
            sky.transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, 10f);
            sky.transform.localScale = new Vector3(width * 1.1f, height * 1.1f, 1f);
        }

        /// <summary>목표 블렌드로 부드럽게 이동하며 전역 프로퍼티 갱신.</summary>
        public void UpdateBlend(float target, float deltaTime)
        {
            _current = Mathf.MoveTowards(_current, target, deltaTime * 0.5f);
            Shader.SetGlobalFloat(GlobalDayNight, _current);
        }

        void OnDestroy()
        {
            if (_skyMaterial != null) Destroy(_skyMaterial);
        }
    }
}
