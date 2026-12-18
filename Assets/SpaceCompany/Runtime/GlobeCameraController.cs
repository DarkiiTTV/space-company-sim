using SpaceCompany.Core.Geo;
using SpaceCompany.Core.Math;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Strategy-map camera that orbits the globe. It looks straight down at a focus point
    /// (latitude, longitude) from an altitude; drag to pan, scroll to zoom.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class GlobeCameraController : MonoBehaviour
    {
        [Header("Start view")]
        [SerializeField] private double startLatitudeDeg = 20;
        [SerializeField] private double startLongitudeDeg = -40;
        [SerializeField] private double startAltitudeM = 20_000_000;

        [Header("Limits")]
        [SerializeField] private double minAltitudeM = 50_000;
        [SerializeField] private double maxAltitudeM = 150_000_000;

        [Header("Feel")]
        [SerializeField] private float dragSensitivity = 1.0f;
        [SerializeField] private float zoomStep = 0.15f;
        [SerializeField] private float keyPanSpeed = 0.6f;
        [SerializeField] private float smoothing = 10f;

        private Camera _camera;
        private double _latitude, _longitude, _altitude;
        private double _targetLatitude, _targetLongitude, _targetAltitude;
        private bool _dragging;

        /// <summary>Set by the HUD so drags that start on a panel don't move the globe.</summary>
        public static System.Func<Vector2, bool> IsPointerOverUi;

        /// <summary>Slow automatic turn of the globe (degrees of longitude per second), e.g. behind the title screen.</summary>
        public double IdleSpinDegPerSecond { get; set; }

        public double LatitudeDeg => _latitude;
        public double LongitudeDeg => _longitude;
        public double AltitudeM => _altitude;
        public Camera Camera => _camera;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _latitude = _targetLatitude = startLatitudeDeg;
            _longitude = _targetLongitude = startLongitudeDeg;
            _altitude = _targetAltitude = startAltitudeM;
        }

        /// <summary>Smoothly moves the view to look down on a point.</summary>
        public void FlyTo(double latitudeDeg, double longitudeDeg, double altitudeM)
        {
            _targetLatitude = Clamp(latitudeDeg, -89, 89);
            _targetLongitude = longitudeDeg;
            _targetAltitude = Clamp(altitudeM, minAltitudeM, maxAltitudeM);
        }

        private void LateUpdate()
        {
            var globe = GlobeContext.Instance;
            if (globe == null || globe.Georeference == null) return;

            HandleInput();

            // Exponential smoothing, taking the short way round in longitude.
            float t = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
            _latitude += (_targetLatitude - _latitude) * t;
            _longitude += Angles.WrapLongitudeDeg(_targetLongitude - _longitude) * t;
            _longitude = Angles.WrapLongitudeDeg(_longitude);
            _targetLongitude = Angles.WrapLongitudeDeg(_targetLongitude);
            _altitude = System.Math.Exp(System.Math.Log(_altitude) + (System.Math.Log(_targetAltitude) - System.Math.Log(_altitude)) * t);

            ApplyTransform(globe);
        }

        private void HandleInput()
        {
            Vector2 mouse = InputAdapter.MousePosition;
            bool overUi = IsPointerOverUi != null && IsPointerOverUi(mouse);

            if (InputAdapter.DragStarted) _dragging = !overUi;
            if (!InputAdapter.DragHeld) _dragging = false;

            // Degrees of arc per screen pixel at the current altitude.
            double visibleArcDeg = System.Math.Min(160, _altitude / Wgs84.EquatorialRadiusM * 57.3 * _camera.fieldOfView / 60.0);
            double degPerPixel = visibleArcDeg / Mathf.Max(1, Screen.height);

            if (_dragging)
            {
                Vector2 delta = InputAdapter.MouseDelta;
                _targetLatitude = Clamp(_targetLatitude - delta.y * degPerPixel * dragSensitivity, -89, 89);
                double lonScale = 1.0 / System.Math.Max(0.2, System.Math.Cos(_targetLatitude * Angles.Deg2Rad));
                _targetLongitude -= delta.x * degPerPixel * dragSensitivity * lonScale;
            }

            float dt = Time.unscaledDeltaTime;
            if (!_dragging && IdleSpinDegPerSecond != 0) _targetLongitude += IdleSpinDegPerSecond * dt;
            double keyStep = visibleArcDeg * keyPanSpeed * dt;
            if (InputAdapter.KeyHeld(GameKey.PanUp)) _targetLatitude = Clamp(_targetLatitude + keyStep, -89, 89);
            if (InputAdapter.KeyHeld(GameKey.PanDown)) _targetLatitude = Clamp(_targetLatitude - keyStep, -89, 89);
            if (InputAdapter.KeyHeld(GameKey.PanLeft)) _targetLongitude -= keyStep;
            if (InputAdapter.KeyHeld(GameKey.PanRight)) _targetLongitude += keyStep;

            float zoom = overUi ? 0 : InputAdapter.ScrollNotches;
            if (InputAdapter.KeyHeld(GameKey.ZoomIn)) zoom += 4 * dt;
            if (InputAdapter.KeyHeld(GameKey.ZoomOut)) zoom -= 4 * dt;
            if (zoom != 0)
            {
                _targetAltitude = Clamp(_targetAltitude * System.Math.Exp(-zoom * zoomStep * 2), minAltitudeM, maxAltitudeM);
            }
        }

        private void ApplyTransform(GlobeContext globe)
        {
            var position = Wgs84.ToEcef(new GeodeticPosition(_latitude, _longitude, _altitude));
            Vector3 worldPosition = globe.EcefToWorld(position);
            Vector3 down = -globe.EcefDirectionToWorld(Wgs84.Up(_latitude, _longitude));
            Vector3 north = globe.EcefDirectionToWorld(Wgs84.North(_latitude, _longitude));

            transform.SetPositionAndRotation(worldPosition, Quaternion.LookRotation(down, north));

            // Keep depth precision usable from low orbit out past geostationary orbit.
            float altitude = (float)_altitude;
            _camera.nearClipPlane = Mathf.Max(10f, altitude * 0.1f);
            _camera.farClipPlane = altitude + (float)Wgs84.EquatorialRadiusM * 2f + 45_000_000f;
        }

        private static double Clamp(double value, double min, double max) =>
            value < min ? min : (value > max ? max : value);
    }
}
