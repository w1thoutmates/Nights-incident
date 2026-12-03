using StarterAssets;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class FirstPersonController : MonoBehaviour
    {
       [Header("Player")]
       [Tooltip("Move speed of the character in m/s")]
       public float MoveSpeed = 4.0f;
       [Tooltip("Sprint speed of the character in m/s")]
       public float SprintSpeed = 6.0f;
       [Tooltip("Rotation speed of the character")]
       public float RotationSpeed = 1.0f;
       [Tooltip("Acceleration and deceleration")]
       public float SpeedChangeRate = 10.0f;

       [Header("Crouch Settings")]
       public bool EnableCrouch = true;
       public float CrouchSpeed = 2.0f;
       public float CrouchHeight = 1.0f;
       private float _defaultHeight;
       private bool _isCrouching = false;

       [Header("Head Bobbing")]
       public bool EnableHeadBob = true;
       public float BobSpeed = 14.0f;
       public float BobAmount = 0.05f;
       private float _defaultPosY = 0.0f;
       private float _timer = 0.0f;

       [Header("FOV & Zoom Settings")]
       public bool EnableDynamicFOV = true;
       public float DefaultFOV = 60.0f;
       public float SprintFOVModifier = 10.0f;
       public float ZoomFOV = 55.0f;
       public float ZoomSpeed = 10.0f;
       private Camera _playerCamera;
       private float _targetFOV;
       // Зум всегда включён; ПКМ не зумит только пока в руке ёмкость (там ПКМ переливает)
       
       [Space(10)]
       [Tooltip("The height the player can jump")]
       public float JumpHeight = 1.2f;
       [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
       public float Gravity = -15.0f;

       [Space(10)]
       [Tooltip("Time required to pass before being able to jump again. Set to 0f to instantly jump again")]
       public float JumpTimeout = 0.1f;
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
       [Tooltip("How far in degrees can you move the camera up")]
       public float TopClamp = 90.0f;
       [Tooltip("How far in degrees can you move the camera down")]
       public float BottomClamp = -90.0f;
       
       [Header("Cinemachine Zoom")]
       [Tooltip("Ссылка на Cinemachine Virtual Camera")]
       public CinemachineCamera cinemachineCamera;
       [Tooltip("Ссылка на InteractionSystem для отключения зума при удержании предмета")]
       public InteractionSystem interaction;
       [SerializeField, Min(0f), Tooltip("Уменьшение угла обзора во время сюжетного разговора с гостем.")]
       private float dialogueZoomDegrees = 6f;
       private float _defaultLensFOV = 60.0f;

       // cinemachine
       private float _cinemachineTargetPitch;

       // player
       private float _speed;
       private float _rotationVelocity;
       private float _verticalVelocity;
       private float _terminalVelocity = 53.0f;

       // timeout deltatime
       private float _jumpTimeoutDelta;
       private float _fallTimeoutDelta;
    
#if ENABLE_INPUT_SYSTEM
       private PlayerInput _playerInput;
#endif
       private CharacterController _controller;
       private StarterAssetsInputs _input;
       private GameObject _mainCamera;

       private Customer _dialogueFocus;
       private bool _zoomDialogueFocus;
       private const float _threshold = 0.01f;

       internal bool PhoneControlsLocked { get; set; }
       internal bool ShiftControlsLocked { get; set; }

       internal Vector2 ShiftViewAngles => new Vector2(transform.eulerAngles.y, _cinemachineTargetPitch);

       internal void SetShiftViewAngles(Vector2 angles)
       {
           transform.rotation = Quaternion.Euler(0f, angles.x, 0f);
           _cinemachineTargetPitch = Mathf.Clamp(angles.y, BottomClamp, TopClamp);
           CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0f, 0f);
       }

       internal void MoveToShiftEntry(Transform entry)
       {
           _controller.enabled = false;
           transform.SetPositionAndRotation(entry.position, entry.rotation);
           _controller.enabled = true;
           _verticalVelocity = 0f;
           _speed = 0f;
           _cinemachineTargetPitch = 0f;
           if (_input != null) _input.jump = false;
           if (CinemachineCameraTarget) CinemachineCameraTarget.transform.localRotation = Quaternion.identity;
           if (cinemachineCamera) cinemachineCamera.PreviousStateIsValid = false;
       }

       public void BeginDialogueFocus(Customer customer) => BeginDialogueFocus(customer, false);

       internal void BeginDialogueFocus(Customer customer, bool zoom)
       {
           _dialogueFocus = customer;
           _zoomDialogueFocus = zoom;
           if (_input != null) _input.jump = false;
           if (CrosshairController.Instance) CrosshairController.Instance.DisableAimMode();
       }

       public void EndDialogueFocus()
       {
           _dialogueFocus = null;
           _zoomDialogueFocus = false;
           if (_input != null) _input.jump = false;
       }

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

       private bool IsHoldingItem
       {
          get { return interaction != null && interaction.IsHoldingItem; }
       }

       private void Awake()
       {
          // get a reference to our main camera
          if (_mainCamera == null)
          {
             _mainCamera = GameObject.FindGameObjectWithTag("MainCamera");
          }

          _playerCamera = _mainCamera.GetComponent<Camera>();
          if (_playerCamera != null)
          {
              DefaultFOV = _playerCamera.fieldOfView;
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
           if (cinemachineCamera == null && CinemachineCameraTarget != null)
           {
               cinemachineCamera = FindFirstObjectByType<CinemachineCamera>();
           }

           if (cinemachineCamera != null)
           {
               DefaultFOV = cinemachineCamera.Lens.FieldOfView;
               _defaultLensFOV = DefaultFOV;
           }

          // reset our timeouts on start
          _jumpTimeoutDelta = JumpTimeout;
          _fallTimeoutDelta = FallTimeout;

          _defaultHeight = _controller.height;
          if (CinemachineCameraTarget != null)
          {
              _defaultPosY = CinemachineCameraTarget.transform.localPosition.y;
              _cinemachineTargetPitch = Mathf.DeltaAngle(0f, CinemachineCameraTarget.transform.localEulerAngles.x);
          }

          if (interaction == null)
          {
             interaction = FindFirstObjectByType<InteractionSystem>();
          }

          _targetFOV = DefaultFOV;
       }

       private void Update()
       {
          if (_dialogueFocus)
          {
              GroundedCheck();
              return;
          }

          if (PhoneControlsLocked || ShiftControlsLocked || DialogueManager.PlayerIsChoosing)
          {
              _input.jump = false;
              JumpAndGravity();
              GroundedCheck();
              _controller.Move(Vector3.up * (_verticalVelocity * Time.deltaTime));
              return;
          }

          JumpAndGravity();
          GroundedCheck();
          Move();
          HandleCrouch();
          HandleZoomAndFOV();
          HandleHeadBob();
       }

       private void LateUpdate()
       {
          if (_dialogueFocus && CinemachineCameraTarget)
          {
              UpdateDialogueFocus();
              return;
          }

          if (!PhoneControlsLocked && !ShiftControlsLocked && !DialogueManager.PlayerIsChoosing) CameraRotation();
       }

       private void UpdateDialogueFocus()
       {
           Transform target = CinemachineCameraTarget.transform;
           Vector3 offset = _dialogueFocus.FocusPosition - target.position;
           Vector3 horizontal = Vector3.ProjectOnPlane(offset, Vector3.up);
           if (horizontal.sqrMagnitude < 0.0001f) return;
           float blend = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
           if (_zoomDialogueFocus && cinemachineCamera)
           {
               float dialogueFov = Mathf.Max(1f, _defaultLensFOV - dialogueZoomDegrees);
               cinemachineCamera.Lens.FieldOfView = Mathf.Lerp(cinemachineCamera.Lens.FieldOfView, dialogueFov, blend);
           }
           transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(horizontal), blend);
           float pitch = -Mathf.Atan2(offset.y, horizontal.magnitude) * Mathf.Rad2Deg;
           _cinemachineTargetPitch = Mathf.Lerp(_cinemachineTargetPitch, Mathf.Clamp(pitch, BottomClamp, TopClamp), blend);
           target.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0f, 0f);
       }

       private void GroundedCheck()
       {
          Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z);
          Grounded = Physics.CheckSphere(spherePosition, GroundedRadius, GroundLayers, QueryTriggerInteraction.Ignore);
       }

       internal Vector2 GetLookDelta()
       {
          if (_input == null || _input.look.sqrMagnitude < _threshold) return Vector2.zero;
          return _input.look * (RotationSpeed * (IsCurrentDeviceMouse ? 1f : Time.deltaTime));
       }

       private void CameraRotation()
       {
          Vector2 lookDelta = GetLookDelta();
          if (lookDelta != Vector2.zero)
          {
             _cinemachineTargetPitch += lookDelta.y;
             _rotationVelocity = lookDelta.x;

             _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);

             CinemachineCameraTarget.transform.localRotation = Quaternion.Euler(_cinemachineTargetPitch, 0.0f, 0.0f);

             transform.Rotate(Vector3.up * _rotationVelocity);
          }
       }

       private AudioSource _stepAudio;
       private float _stepDistance;

       private void Move()
       {
          float targetSpeed = MoveSpeed;

          if (_isCrouching)
          {
              targetSpeed = CrouchSpeed;
          }
          else
          {
              targetSpeed = _input.sprint ? SprintSpeed : MoveSpeed;
          }

          if (_input.move == Vector2.zero) targetSpeed = 0.0f;

          float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude;

          float speedOffset = 0.1f;
          float inputMagnitude = _input.analogMovement ? _input.move.magnitude : 1f;

          if (currentHorizontalSpeed < targetSpeed - speedOffset || currentHorizontalSpeed > targetSpeed + speedOffset)
          {
             _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude, Time.deltaTime * SpeedChangeRate);
             _speed = Mathf.Round(_speed * 1000f) / 1000f;
          }
          else
          {
             _speed = targetSpeed;
          }

          Vector3 inputDirection = new Vector3(_input.move.x, 0.0f, _input.move.y).normalized;

          if (_input.move != Vector2.zero)
          {
             inputDirection = transform.right * _input.move.x + transform.forward * _input.move.y;
          }

          Vector3 previousPosition = transform.position;
          _controller.Move(inputDirection.normalized * (_speed * Time.deltaTime) + new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);

          if (!_controller.isGrounded || _input.move == Vector2.zero)
          {
              _stepDistance = 0f;
              return;
          }

          BarSoundscape audio = BarSoundscape.For(this);
          if (audio)
          {
              Bounds bounds = _controller.bounds;
              Vector3 feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
              float strideScale = _isCrouching ? .86f : 1f;
              float volumeScale = _isCrouching ? .46f : _input.sprint ? 1.2f : 1f;
              audio.Step(transform, feet, transform.position - previousPosition, true, strideScale,
                  volumeScale, ref _stepDistance, ref _stepAudio);
          }
       }

       private void HandleCrouch()
       {
           if (!EnableCrouch) return;

           if (Input.GetKeyDown(KeyCode.LeftControl))
           {
               _isCrouching = !_isCrouching;
           }

           float targetHeight = _isCrouching ? CrouchHeight : _defaultHeight;
           float oldHeight = _controller.height;
           _controller.height = Mathf.Lerp(oldHeight, targetHeight, Time.deltaTime * 10f);
           _controller.center += Vector3.up * ((_controller.height - oldHeight) * 0.5f);
       }

       private void HandleZoomAndFOV()
       {
           bool isAiming = Input.GetMouseButton(1) && !IsHoldingItem;

           if (CrosshairController.Instance != null && 
               CrosshairController.Instance.EnableCrosshair &&
               CrosshairController.Instance.CrosshairImage != null)
           {
               if (isAiming)
               {
                   CrosshairController.Instance.EnableAimMode();
               }
               else
               {
                   CrosshairController.Instance.DisableAimMode();
               }
           }

           if (EnableDynamicFOV)
           {
               if (isAiming)
               {
                   _targetFOV = ZoomFOV;
               }
               else if (_input.sprint && _input.move != Vector2.zero && !_isCrouching)
               {
                   _targetFOV = _defaultLensFOV + SprintFOVModifier;
               }
               else
               {
                   _targetFOV = _defaultLensFOV;
               }
           }
           else
           {
               _targetFOV = _defaultLensFOV;
           }

           if (cinemachineCamera != null)
           {
               float newFOV = Mathf.Lerp(
                   cinemachineCamera.Lens.FieldOfView, 
                   _targetFOV, 
                   Time.deltaTime * ZoomSpeed
               );

               cinemachineCamera.Lens.FieldOfView = newFOV;

           }
       }

       private void HandleHeadBob()
       {
           if (CinemachineCameraTarget == null) return;

           float eyeHeight = _defaultPosY + _controller.height - _defaultHeight;

           if (EnableHeadBob && _controller.isGrounded && _input.move.magnitude > 0.1f)
           {
               float currentBobSpeed = BobSpeed * (_input.sprint ? 1.5f : 1.0f);
               if (_isCrouching) currentBobSpeed *= 0.6f;

               _timer += Time.deltaTime * currentBobSpeed;
               float newPosY = eyeHeight + Mathf.Sin(_timer) * BobAmount;
               CinemachineCameraTarget.transform.localPosition = new Vector3(
                   CinemachineCameraTarget.transform.localPosition.x,
                   newPosY,
                   CinemachineCameraTarget.transform.localPosition.z
               );
           }
           else
           {
               _timer = 0;
               Vector3 localPos = CinemachineCameraTarget.transform.localPosition;
               localPos.y = Mathf.Lerp(localPos.y, eyeHeight, Time.deltaTime * 10f);
               CinemachineCameraTarget.transform.localPosition = localPos;
           }
       }

       private void JumpAndGravity()
       {
          if (Grounded)
          {
             _fallTimeoutDelta = FallTimeout;

             if (_verticalVelocity < 0.0f)
             {
                _verticalVelocity = -2f;
             }

             if (_input.jump && _jumpTimeoutDelta <= 0.0f && !_isCrouching)
             {
                _verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);
             }

             if (_jumpTimeoutDelta >= 0.0f)
             {
                _jumpTimeoutDelta -= Time.deltaTime;
             }
          }
          else
          {
             _jumpTimeoutDelta = JumpTimeout;

             if (_fallTimeoutDelta >= 0.0f)
             {
                _fallTimeoutDelta -= Time.deltaTime;
             }

             _input.jump = false;
          }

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

          Gizmos.DrawSphere(new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z), GroundedRadius);
       }
    }
