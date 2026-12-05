using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace StarterAssets
{
	[RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM
	[RequireComponent(typeof(PlayerInput))]
#endif
	public class FirstPersonController : MonoBehaviour
	{
		/// <summary>
		/// Внешняя камера (орбита третьего лица), которая сама ведёт обзор при
		/// UseExternalCameraControl. Через неё CaptureFacing/ApplyFacing/SetFacingYaw
		/// продолжают работать для сценок и смены сцен.
		/// </summary>
		public interface IExternalCamera
		{
			float Yaw { get; }
			float Pitch { get; }
			void SetView(float yaw, float pitch, bool snap);
			void SetYaw(float yaw, bool snap);
			void SetScriptedView(float yaw, float pitch, bool snap);
			void ResetToCorridor(bool snap);
		}

		[Header("Player")]
		[Tooltip("Move speed of the character in m/s")]
		public float MoveSpeed = 4.0f;
		[Tooltip("Rotation speed of the character")]
		public float RotationSpeed = 1.0f;
		[Tooltip("Acceleration and deceleration")]
		public float SpeedChangeRate = 10.0f;

		[Space(10)]
		[Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
		public float Gravity = -15.0f;

		[Space(10)]
		[Tooltip("Time required to pass before entering the fall state. Useful for walking down stairs")]
		public float FallTimeout = 0.15f;

		[Header("Player Grounded")]
		[Tooltip("If the character is grounded or not. Not part of the CharacterController built in grounded check")]
		public bool Grounded = true;
		[Tooltip("Useful for rough ground")]
		public float GroundedOffset = -0.14f;
		[Tooltip("The radius of the grounded check. Should match the radius of the CharacterController")]
		public float GroundedRadius = 0.5f;
		[Tooltip("What layers the character uses as ground")]
		public LayerMask GroundLayers;

		[Header("Cinemachine")]
		[Tooltip("The follow target set in the Cinemachine Virtual Camera that the camera will follow")]
		public GameObject CinemachineCameraTarget;
		[Tooltip("Maximum camera pitch magnitude. Keeps the camera from flipping upside down.")]
		public float CameraPitchLimit = 89.0f;

		[Header("Fixed room camera (optional)")]
		[Tooltip("Let a separate scene camera handle look input instead of rotating the player camera target.")]
		public bool UseExternalCameraControl;
		[Tooltip("Optional camera whose horizontal axes define movement. Leave empty for the original controls.")]
		public Transform MovementReference;
		[Tooltip("Character turning speed when using camera-relative movement, in degrees per second.")]
		public float MovementTurnSpeed = 540.0f;

		/// <summary>Регистрируется камерой третьего лица в OnEnable; не сериализуется.</summary>
		public IExternalCamera ExternalCamera { get; set; }

		private bool HasExternalCamera => UseExternalCameraControl && ExternalCamera != null;

		// cinemachine
		private float _cinemachineTargetPitch;
		private float _cameraYaw;

		// player
		private float _speed;
		private float _rotationVelocity;
		private float _verticalVelocity;
		private float _terminalVelocity = 53.0f;

		// timeout deltatime
		private float _fallTimeoutDelta;

	
#if ENABLE_INPUT_SYSTEM
		private PlayerInput _playerInput;
#endif
		private CharacterController _controller;
		private StarterAssetsInputs _input;
		private GameObject _mainCamera;

		private const float _threshold = 0.01f;

		private bool IsCurrentDeviceMouse
		{
			get
			{
				#if ENABLE_INPUT_SYSTEM
				return _playerInput.currentControlScheme == "KeyboardMouse";
				#else
				return false;
				#endif
			}
		}

		private void Awake()
		{
			// get a reference to our main camera
			if (_mainCamera == null)
			{
				_mainCamera = GameObject.FindGameObjectWithTag("MainCamera");
			}
		}

		private void Start()
		{
			_controller = GetComponent<CharacterController>();
			_input = GetComponent<StarterAssetsInputs>();
#if ENABLE_INPUT_SYSTEM
			_playerInput = GetComponent<PlayerInput>();
#else
			Debug.LogError( "Starter Assets package is missing dependencies. Please use Tools/Starter Assets/Reinstall Dependencies to fix it");
#endif

			// reset our timeout on start
			_fallTimeoutDelta = FallTimeout;

			_cameraYaw = transform.eulerAngles.y;
			_cinemachineTargetPitch = CinemachineCameraTarget == null
				? 0.0f
				: NormalizeAngle(CinemachineCameraTarget.transform.localEulerAngles.x);
		}

		private void Update()
		{
			// Заправка (и другие сценки) замораживают персонажа на месте: игрок стоит
			// у колонки, пока идёт отпуск топлива, и не может уйти или отъехать камерой.
			// Сам ввод не трогаем — его пишет PlayerInput каждый кадр; заморозка живёт
			// внутри Move() и LateUpdate(), иначе два источника правды спорили бы за _input.
			ApplyGravity();
			GroundedCheck();
			Move();
		}

		private void LateUpdate()
		{
			if (PlayerControlLock.IsLocked || UseExternalCameraControl)
			{
				return;
			}

			CameraRotation();
		}

		private void GroundedCheck()
		{
			// set sphere position, with offset
			Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z);
			Grounded = Physics.CheckSphere(spherePosition, GroundedRadius, GroundLayers, QueryTriggerInteraction.Ignore);
		}

		private void CameraRotation()
		{
			if (_input.look.sqrMagnitude >= _threshold)
			{
				//Don't multiply mouse input by Time.deltaTime
				float deltaTimeMultiplier = IsCurrentDeviceMouse ? 1.0f : Time.deltaTime;

				_cinemachineTargetPitch += _input.look.y * RotationSpeed * deltaTimeMultiplier;
				_rotationVelocity = _input.look.x * RotationSpeed * deltaTimeMultiplier;

				_cinemachineTargetPitch = Mathf.Clamp(
					_cinemachineTargetPitch,
					-CameraPitchLimit,
					CameraPitchLimit);

				// Update Cinemachine camera target pitch
				CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0.0f, 0.0f);

				_cameraYaw += _rotationVelocity;
				transform.rotation = Quaternion.Euler(0.0f, _cameraYaw, 0.0f);
			}
		}

		/// <summary>
		/// Состояние камеры, которое нужно пережить смену сцены: диагональ, смещение
		/// внутри коридора и наклон. Без этого после возврата камера смотрела бы
		/// туда, куда указывает точка спавна, а не туда, куда игрок её повернул.
		/// </summary>
		public readonly struct CameraFacing
		{
			public readonly float BaseYaw;
			public readonly float YawOffset;
			public readonly float Pitch;

			public CameraFacing(float baseYaw, float yawOffset, float pitch)
			{
				BaseYaw = baseYaw;
				YawOffset = yawOffset;
				Pitch = pitch;
			}
		}

		/// <summary>Снимок текущего положения камеры для восстановления после смены сцены.</summary>
		public CameraFacing CaptureFacing()
		{
			if (HasExternalCamera)
			{
				return new CameraFacing(ExternalCamera.Yaw, 0.0f, ExternalCamera.Pitch);
			}

			return new CameraFacing(_cameraYaw, 0.0f, _cinemachineTargetPitch);
		}

		/// <summary>Восстанавливает снимок камеры, сделанный до перехода в другую сцену.</summary>
		public void ApplyFacing(CameraFacing facing)
		{
			ApplyFacing(facing, false);
		}

		/// <summary>Поворачивает камеру вне обычного коридора на время сюжетной сцены.</summary>
		public void ApplyCutsceneFacing(CameraFacing facing)
		{
			ApplyFacing(facing, true);
		}

		private void ApplyFacing(CameraFacing facing, bool scripted)
		{
			_cameraYaw = NormalizeAngle(facing.BaseYaw + facing.YawOffset);
			transform.rotation = Quaternion.Euler(0.0f, _cameraYaw, 0.0f);

			if (HasExternalCamera)
			{
				if (scripted)
				{
					ExternalCamera.SetScriptedView(_cameraYaw, facing.Pitch, false);
				}
				else
				{
					ExternalCamera.SetView(_cameraYaw, facing.Pitch, false);
				}

				return;
			}

			if (CinemachineCameraTarget != null)
			{
				_cinemachineTargetPitch = Mathf.Clamp(facing.Pitch, -CameraPitchLimit, CameraPitchLimit);
				CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0.0f, 0.0f);
			}
		}

		/// <summary>
		/// Ставит игрока в направление точки спавна и передаёт этот угол камере.
		/// Внешняя орбитальная камера при этом сохраняет собственный ограниченный коридор.
		/// </summary>
		public void SetFacingYaw(float yaw)
		{
			_cameraYaw = NormalizeAngle(yaw);
			transform.rotation = Quaternion.Euler(0.0f, _cameraYaw, 0.0f);

			if (HasExternalCamera)
			{
				// При спавне камера возвращается в заданный сценой центр коридора,
				// не подстраивая постоянный ракурс под направление точки появления.
				ExternalCamera.ResetToCorridor(true);
			}
		}

		/// <summary>
		/// Возвращает камеру в середину её коридора и на стартовый наклон, не меняя сам коридор.
		/// Вызывается после телепорта: точка спавна задаёт только позицию, а направление
		/// всегда остаётся диагональю между осями X и Z, иначе камера «прыгает» на первом движении мыши.
		/// </summary>
		public void RestoreCameraCorridor()
		{
			if (HasExternalCamera)
			{
				ExternalCamera.ResetToCorridor(true);
				_cameraYaw = ExternalCamera.Yaw;
				transform.rotation = Quaternion.Euler(0.0f, _cameraYaw, 0.0f);
				return;
			}

			_cameraYaw = transform.eulerAngles.y;
			transform.rotation = Quaternion.Euler(0.0f, _cameraYaw, 0.0f);

			if (CinemachineCameraTarget != null)
			{
				_cinemachineTargetPitch = Mathf.Clamp(_cinemachineTargetPitch, -CameraPitchLimit, CameraPitchLimit);
				CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0.0f, 0.0f);
			}
		}

		/// <summary>Приводит угол к диапазону −180…180, чтобы зажим работал и после нескольких оборотов.</summary>
		private static float NormalizeAngle(float angle)
		{
			angle %= 360f;
			if (angle > 180f) angle -= 360f;
			if (angle < -180f) angle += 360f;
			return angle;
		}

		private void Move()
		{
			// Shift игнорируется, а при низком тепле станции скорость ходьбы снижается.
			StationHeatSystem heat = StationHeatSystem.Active;
			bool isCold = heat != null && heat.IsCold;
			float targetSpeed = isCold ? MoveSpeed * 0.6f : MoveSpeed;

			// Заморозка на время заправки: вход игнорируется, персонаж гасит скорость
			// и остаётся стоять там, где начал заправку. Диалог сюда же попадает через
			// IsMoveLocked — идти нельзя, а камерой крутить можно.
			bool frozen = PlayerControlLock.IsMoveLocked;
			Vector2 moveInput = frozen ? Vector2.zero : _input.move;

			// a simplistic acceleration and deceleration designed to be easy to remove, replace, or iterate upon

			// note: Vector2's == operator uses approximation so is not floating point error prone, and is cheaper than magnitude
			// if there is no input, set the target speed to 0
			if (moveInput == Vector2.zero) targetSpeed = 0.0f;

			// a reference to the players current horizontal velocity
			float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude;

			float speedOffset = 0.1f;
			float inputMagnitude = _input.analogMovement ? moveInput.magnitude : 1f;

			// accelerate or decelerate to target speed
			if (currentHorizontalSpeed < targetSpeed - speedOffset || currentHorizontalSpeed > targetSpeed + speedOffset)
			{
				// creates curved result rather than a linear one giving a more organic speed change
				// note T in Lerp is clamped, so we don't need to clamp our speed
				_speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude, Time.deltaTime * SpeedChangeRate);

				// round speed to 3 decimal places
				_speed = Mathf.Round(_speed * 1000f) / 1000f;
			}
			else
			{
				_speed = targetSpeed;
			}

			// normalise input direction
			Vector3 inputDirection = new Vector3(moveInput.x, 0.0f, moveInput.y).normalized;

			// note: Vector2's != operator uses approximation so is not floating point error prone, and is cheaper than magnitude
			// if there is a move input rotate player when the player is moving
			if (moveInput != Vector2.zero)
			{
				if (MovementReference != null)
				{
					// Keep WASD aligned with the screen, independent of the character's facing.
					inputDirection = GetCameraRelativeDirection(MovementReference.rotation, moveInput);
					if (inputDirection.sqrMagnitude > _threshold)
					{
						Quaternion facing = Quaternion.LookRotation(inputDirection, Vector3.up);
						transform.rotation = Quaternion.RotateTowards(
							transform.rotation, facing, MovementTurnSpeed * Time.deltaTime);
					}
				}
				else
				{
					inputDirection = transform.right * moveInput.x + transform.forward * moveInput.y;
				}
			}

			// move the player
			_controller.Move(inputDirection.normalized * (_speed * Time.deltaTime) + new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);
		}

		/// <summary>Projects camera axes onto the floor, preserving screen-relative WASD at steep pitch.</summary>
		public static Vector3 GetCameraRelativeDirection(Quaternion cameraRotation, Vector2 input)
		{
			Vector3 forward = Vector3.ProjectOnPlane(cameraRotation * Vector3.forward, Vector3.up);
			if (forward.sqrMagnitude < 0.0001f)
			{
				// A directly overhead camera still has a useful screen-up direction.
				forward = Vector3.ProjectOnPlane(cameraRotation * Vector3.up, Vector3.up);
			}
			forward.Normalize();
			Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
			return Vector3.ClampMagnitude(right * input.x + forward * input.y, 1.0f);
		}

		// Прыжка нет: персонаж только ходит. Гравитация остаётся, чтобы не улетать с краёв
		// и корректно спускаться по склонам, но вверх игрок не поднимается никогда.
		private void ApplyGravity()
		{
			if (Grounded)
			{
				// reset the fall timeout timer
				_fallTimeoutDelta = FallTimeout;

				// stop our velocity dropping infinitely when grounded
				if (_verticalVelocity < 0.0f)
				{
					_verticalVelocity = -2f;
				}
			}
			else
			{
				// fall timeout
				if (_fallTimeoutDelta >= 0.0f)
				{
					_fallTimeoutDelta -= Time.deltaTime;
				}
			}

			// apply gravity over time if under terminal (multiply by delta time twice to linearly speed up over time)
			if (_verticalVelocity < _terminalVelocity)
			{
				_verticalVelocity += Gravity * Time.deltaTime;
			}
		}

		private static float ClampAngle(float lfAngle, float lfMin, float lfMax)
		{
			if (lfAngle < -360f) lfAngle += 360f;
			if (lfAngle > 360f) lfAngle -= 360f;
			return Mathf.Clamp(lfAngle, lfMin, lfMax);
		}

		private void OnDrawGizmosSelected()
		{
			Color transparentGreen = new Color(0.0f, 1.0f, 0.0f, 0.35f);
			Color transparentRed = new Color(1.0f, 0.0f, 0.0f, 0.35f);

			if (Grounded) Gizmos.color = transparentGreen;
			else Gizmos.color = transparentRed;

			// when selected, draw a gizmo in the position of, and matching radius of, the grounded collider
			Gizmos.DrawSphere(new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z), GroundedRadius);
		}
	}
}
