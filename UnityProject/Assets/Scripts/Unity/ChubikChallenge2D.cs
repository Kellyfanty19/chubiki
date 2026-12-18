#if UNITY_5_3_OR_NEWER
using System.Collections.Generic;
using Chubiki.Models;
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Runs all 4 playable 2D spatial challenges in Unity using arrow sprites
    /// (left.png, right.png, top.png, floor.png) as placeholders and PlobMain.png for wall copies.
    /// </summary>
    public class ChubikChallenge2D : MonoBehaviour
    {
        private enum GazeDir
        {
            Left = 0,
            Right = 1,
            Up = 2,
            Down = 3
        }

        [Header("Placeholder Arrow & Copy Sprites")]
        [SerializeField] private Sprite? arrowLeftSprite;
        [SerializeField] private Sprite? arrowRightSprite;
        [SerializeField] private Sprite? arrowUpSprite;
        [SerializeField] private Sprite? arrowDownSprite;
        [SerializeField] private Sprite? plobCopySprite;

        [Header("Scene References")]
        [SerializeField] private StoryController? storyController;
        [SerializeField] private Transform? playerTransform;
        [SerializeField] private ChubikNPC2D? plobNpc;
        [SerializeField] private ChubikNPC2D? blimNpc;
        [SerializeField] private ChubikNPC2D? nanoNpc;
        [SerializeField] private ChubikNPC2D? dapNpc;
        [SerializeField] private ButterflyPickup2D? butterfly;

        // PlobWall state
        private readonly List<GameObject> _plobWallObjects = new();

        // BlimGaze state
        private bool _blimActive;
        private int _blimStep;
        private int _blimTotalSteps = 6;
        private int _blimMistakes;
        private bool _blimShifting;
        private Vector3 _blimShiftTarget;
        private int _blimShiftIndex;
        private readonly GazeDir[] _blimSequence =
        {
            GazeDir.Left,
            GazeDir.Right,
            GazeDir.Up,
            GazeDir.Down,
            GazeDir.Left,
            GazeDir.Right,
            GazeDir.Up
        };
        private readonly string[] _blimLines =
        {
            "Я же тебе показываю!",
            "Смотри куда я смотрю!",
            "Смотри туда!"
        };
        private readonly Vector3[] _blimShiftOffsets =
        {
            new Vector3(2.6f, 1.0f, 0f),
            new Vector3(-2.6f, -1.0f, 0f),
            new Vector3(2.0f, -2.0f, 0f),
            new Vector3(-2.4f, 1.4f, 0f)
        };
        private GameObject? _blimArrowGo;
        private SpriteRenderer? _blimArrowSr;

        // NanoEscort / NanoRunAway state
        private bool _nanoActive;
        private bool _nanoRunningAway;
        private bool _nanoReturningToPlayer;
        private bool _nanoHasEscaped;
        private Vector3 _nanoRunTarget;
        private float _playerStillTimer;
        private Vector3 _lastPlayerPos;
        private GameObject? _nanoArrowGo;
        private SpriteRenderer? _nanoArrowSr;
        private float _nanoShoutCooldown;
        private bool _nanoWaitHintShown;

        // DapHills state
        private bool _dapActive;
        private int _dapHillIndex;
        private const int DapHillCount = 3;
        private readonly Vector3[] _dapHillPositions = new Vector3[DapHillCount];
        private GameObject? _activeDapHillGo;

        private void Awake()
        {
            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
        }

        private void Update()
        {
            if (storyController == null || storyController.IsPaused)
            {
                return;
            }

            if (_blimActive) UpdateBlimGaze();
            if (_nanoActive) UpdateNanoEscort();
            if (_dapActive) UpdateDapHills();
        }

        // ------------------------------------------------------------------
        // 1. PLOB WALL (spawns 3 blue Plob copies + arrow hints)
        // ------------------------------------------------------------------
        public void SpawnPlobWall()
        {
            ClearPlobWall();
            if (plobNpc == null)
            {
                return;
            }

            Vector3 basePos = plobNpc.transform.position;
            Vector3[] copyOffsets =
            {
                new Vector3(3.2f, 2.2f, 0f),
                new Vector3(3.2f, 0f, 0f),
                new Vector3(3.2f, -2.2f, 0f)
            };

            for (int i = 0; i < copyOffsets.Length; i++)
            {
                var copyGo = new GameObject($"PlobCopy_{i}", typeof(SpriteRenderer), typeof(BoxCollider2D));
                copyGo.transform.position = basePos + copyOffsets[i];
                copyGo.transform.localScale = new Vector3(0.12f, 0.12f, 1f);

                var sr = copyGo.GetComponent<SpriteRenderer>();
                sr.sprite = plobCopySprite;
                sr.color = new Color(0.65f, 0.80f, 1f, 0.92f);

                var col = copyGo.GetComponent<BoxCollider2D>();
                col.isTrigger = false;

                _plobWallObjects.Add(copyGo);
            }

            // Placeholder arrow hints pointing around the wall
            SpawnStaticArrow("PlobWallHint_Up", basePos + new Vector3(3.2f, 4.1f, 0f), arrowUpSprite, 0.12f, new Color(0.3f, 0.6f, 1f, 0.95f));
            SpawnStaticArrow("PlobWallHint_Left", basePos + new Vector3(1.6f, 4.1f, 0f), arrowLeftSprite, 0.12f, new Color(0.3f, 0.6f, 1f, 0.95f));

            // Push player back to the right so they weave around the wall copies
            if (playerTransform != null)
            {
                playerTransform.position = basePos + new Vector3(6.5f, 0f, 0f);
            }

            storyController?.ShowQuestStatus("Плоб выставил стену из своих копий! Обойди их по стрелкам.");
        }

        private void SpawnStaticArrow(string name, Vector3 pos, Sprite? sprite, float scale, Color tint)
        {
            if (sprite == null)
            {
                return;
            }

            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.position = pos;
            go.transform.localScale = new Vector3(scale, scale, 1f);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingOrder = 5;

            _plobWallObjects.Add(go);
        }

        public void ClearPlobWall()
        {
            for (int i = 0; i < _plobWallObjects.Count; i++)
            {
                if (_plobWallObjects[i] != null)
                {
                    Destroy(_plobWallObjects[i]);
                }
            }

            _plobWallObjects.Clear();
        }

        // ------------------------------------------------------------------
        // 2. BLIM GAZE (5/6/7 directional cues by difficulty; Blim shifts every 2 steps)
        // ------------------------------------------------------------------
        public void StartBlimGazeChallenge()
        {
            if (blimNpc == null)
            {
                return;
            }

            _blimActive = true;
            _blimStep = 0;
            _blimMistakes = 0;
            _blimShifting = false;
            _blimShiftIndex = 0;

            if (storyController != null && storyController.Engine != null)
            {
                _blimTotalSteps = storyController.Engine.Difficulty.Level switch
                {
                    DifficultyLevel.Easy => 5,
                    DifficultyLevel.Medium => 6,
                    DifficultyLevel.Hard => 7,
                    _ => 6
                };
            }
            else
            {
                _blimTotalSteps = 6;
            }

            _blimTotalSteps = Mathf.Clamp(_blimTotalSteps, 1, _blimSequence.Length);

            EnsureBlimArrow();
            UpdateBlimArrowVisual();
            if (storyController != null)
            {
                storyController.ShowQuestStatus($"Блим: «{_blimLines[0]}» — нажми стрелку/WASD по направлению над Блимом (0/{_blimTotalSteps}).");
            }
        }

        private void EnsureBlimArrow()
        {
            if (_blimArrowGo != null)
            {
                _blimArrowGo.SetActive(true);
                return;
            }

            _blimArrowGo = new GameObject("BlimGazeArrow", typeof(SpriteRenderer));
            _blimArrowGo.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
            _blimArrowSr = _blimArrowGo.GetComponent<SpriteRenderer>();
            _blimArrowSr.sortingOrder = 10;
            _blimArrowSr.color = new Color(0.95f, 0.40f, 0.72f, 1f);
        }

        private void UpdateBlimArrowVisual()
        {
            if (_blimArrowSr == null || blimNpc == null)
            {
                return;
            }

            GazeDir target = _blimSequence[Mathf.Clamp(_blimStep, 0, _blimSequence.Length - 1)];
            _blimArrowSr.sprite = GetSpriteForDir(target);
        }

        private void UpdateBlimGaze()
        {
            if (blimNpc == null || playerTransform == null || storyController == null)
            {
                return;
            }

            if (_blimArrowGo != null)
            {
                float hover = Mathf.Sin(Time.time * 4f) * 0.12f;
                _blimArrowGo.transform.position = blimNpc.transform.position + new Vector3(0f, 2.0f + hover, 0f);
            }

            if (storyController.IsDialogueOpen)
            {
                return;
            }

            if (_blimShifting)
            {
                blimNpc.transform.position = Vector2.MoveTowards(
                    blimNpc.transform.position,
                    _blimShiftTarget,
                    4.2f * Time.deltaTime);

                if (Vector2.Distance(blimNpc.transform.position, _blimShiftTarget) <= 0.05f)
                {
                    blimNpc.transform.position = _blimShiftTarget;
                    _blimShifting = false;
                    blimNpc.SetSolidColliderEnabled(true);
                    UpdateBlimArrowVisual();
                    string line = _blimLines[_blimStep % _blimLines.Length];
                    storyController.ShowQuestStatus($"Блим: «{line}» ({_blimStep}/{_blimTotalSteps}).");
                }

                return;
            }

            float dist = Vector2.Distance(playerTransform.position, blimNpc.transform.position);
            if (dist > 5.5f)
            {
                return;
            }

            GazeDir? pressed = ReadDirectionKeyDown();
            if (!pressed.HasValue)
            {
                return;
            }

            GazeDir expected = _blimSequence[_blimStep];
            if (pressed.Value == expected)
            {
                _blimStep++;
                if (_blimStep >= _blimTotalSteps)
                {
                    _blimActive = false;
                    _blimShifting = false;
                    blimNpc.SetSolidColliderEnabled(true);
                    if (_blimArrowGo != null) _blimArrowGo.SetActive(false);
                    blimNpc.CompleteQuest();
                }
                else if (_blimStep % 2 == 0)
                {
                    Vector3 offset = _blimShiftOffsets[_blimShiftIndex % _blimShiftOffsets.Length];
                    _blimShiftIndex++;
                    Vector3 rawTarget = blimNpc.transform.position + offset;
                    _blimShiftTarget = new Vector3(
                        Mathf.Clamp(rawTarget.x, -20f, 20f),
                        Mathf.Clamp(rawTarget.y, -20f, 20f),
                        blimNpc.transform.position.z);

                    _blimShifting = true;
                    blimNpc.SetSolidColliderEnabled(false);
                    storyController.ShowQuestStatus($"Блим отошёл в сторону! Подойди ближе и следи за стрелкой ({_blimStep}/{_blimTotalSteps}).");
                }
                else
                {
                    UpdateBlimArrowVisual();
                    string line = _blimLines[_blimStep % _blimLines.Length];
                    storyController.ShowQuestStatus($"Верно! Блим: «{line}» ({_blimStep}/{_blimTotalSteps}).");
                }
            }
            else
            {
                _blimMistakes++;
                storyController.ApplyChallengeMoodPenalty(-6);
                int patienceLimit = storyController.Engine != null
                    ? storyController.Engine.Difficulty.PatienceLimit
                    : 4;

                if (_blimMistakes >= patienceLimit)
                {
                    _blimStep = 0;
                    _blimMistakes = 0;
                    _blimShifting = false;
                    blimNpc.SetSolidColliderEnabled(true);
                    UpdateBlimArrowVisual();
                    storyController.ShowQuestStatus($"Блим надулся! Попробуй снова смотреть туда, куда показывает стрелка (0/{_blimTotalSteps}).");
                }
                else
                {
                    storyController.ShowQuestStatus($"Не туда! Блим обиделся ({_blimMistakes}/{patienceLimit}).");
                }
            }
        }

        private static GazeDir? ReadDirectionKeyDown()
        {
            if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)) return GazeDir.Left;
            if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) return GazeDir.Right;
            if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) return GazeDir.Up;
            if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)) return GazeDir.Down;
            return null;
        }

        // ------------------------------------------------------------------
        // 3. NANO ESCORT / RUN AWAY
        //    - Escort (false): Nano stays strictly inside player's FOV
        //    - RunAway (true): Nano bolts off-screen; catch him or stand still 2.5s
        // ------------------------------------------------------------------
        public void StartNanoEscortChallenge(bool startWithRunAway)
        {
            if (nanoNpc == null)
            {
                return;
            }

            _nanoActive = true;
            _nanoRunningAway = startWithRunAway;
            _nanoReturningToPlayer = false;
            _nanoHasEscaped = false;
            _playerStillTimer = 0f;
            _nanoShoutCooldown = 0f;
            _nanoWaitHintShown = false;
            nanoNpc.SetSolidColliderEnabled(false);

            if (playerTransform != null)
            {
                _lastPlayerPos = playerTransform.position;
            }

            EnsureNanoArrow();

            if (_nanoRunningAway)
            {
                Vector3 nanoPos = nanoNpc.transform.position;
                Vector2 awayDir = playerTransform != null
                    ? (Vector2)(nanoPos - playerTransform.position)
                    : Vector2.right;
                if (awayDir.sqrMagnitude < 0.001f)
                {
                    awayDir = Vector2.right;
                }

                awayDir.Normalize();
                Vector3 rawTarget = nanoPos + (Vector3)(awayDir * 14f);
                _nanoRunTarget = new Vector3(
                    Mathf.Clamp(rawTarget.x, -20f, 20f),
                    Mathf.Clamp(rawTarget.y, -20f, 20f),
                    nanoPos.z);

                if (storyController != null)
                {
                    storyController.ShowQuestStatus("Нано обиделся и убежал! Догони его по стрелке или постой на месте 2.5 сек.");
                }
            }
            else
            {
                if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
                if (storyController != null)
                {
                    storyController.ShowQuestStatus("Иди рядом с Нано до точки сбора у регистрации!");
                }
            }
        }

        private void EnsureNanoArrow()
        {
            if (_nanoArrowGo != null)
            {
                return;
            }

            _nanoArrowGo = new GameObject("NanoTrackerArrow", typeof(SpriteRenderer));
            _nanoArrowGo.transform.localScale = new Vector3(0.12f, 0.12f, 1f);
            _nanoArrowSr = _nanoArrowGo.GetComponent<SpriteRenderer>();
            _nanoArrowSr.sortingOrder = 10;
            _nanoArrowSr.color = new Color(0.98f, 0.85f, 0.15f, 1f);
        }

        private void UpdateNanoEscort()
        {
            if (nanoNpc == null || playerTransform == null || storyController == null)
            {
                return;
            }

            Transform? regSpot = nanoNpc.RegistrationSpot;
            if (regSpot == null)
            {
                _nanoActive = false;
                _nanoRunningAway = false;
                nanoNpc.CompleteQuest();
                return;
            }

            if (_nanoShoutCooldown > 0f)
            {
                _nanoShoutCooldown -= Time.deltaTime;
            }

            Vector3 nanoPos = nanoNpc.transform.position;
            Vector3 playerPos = playerTransform.position;
            Vector3 spotPos = regSpot.position;

            float distToPlayer = Vector2.Distance(nanoPos, playerPos);
            float distToSpot = Vector2.Distance(nanoPos, spotPos);

            float moved = Vector2.Distance(playerPos, _lastPlayerPos);
            _lastPlayerPos = playerPos;
            _playerStillTimer = moved < 0.01f ? _playerStillTimer + Time.deltaTime : 0f;

            if (_nanoRunningAway)
            {
                if (_nanoArrowGo != null && _nanoArrowSr != null)
                {
                    _nanoArrowGo.SetActive(true);
                    _nanoArrowGo.transform.position = playerPos + new Vector3(0f, 1.8f, 0f);
                    Vector2 dir = (nanoPos - playerPos).normalized;
                    _nanoArrowSr.sprite = GetSpriteForVector(dir);
                }

                if (!_nanoReturningToPlayer)
                {
                    nanoNpc.transform.position = Vector2.MoveTowards(nanoPos, _nanoRunTarget, 11.5f * Time.deltaTime);

                    if (distToPlayer >= 5.5f || Vector2.Distance(nanoNpc.transform.position, _nanoRunTarget) <= 0.4f)
                    {
                        _nanoHasEscaped = true;
                    }

                    if (_nanoHasEscaped && distToPlayer <= 2.6f)
                    {
                        _nanoRunningAway = false;
                        _nanoReturningToPlayer = false;
                        _nanoHasEscaped = false;
                        _nanoWaitHintShown = false;
                        if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
                        storyController.ShowQuestStatus("Ты догнал Нано! Теперь иди рядом с ним к регистрации.");
                    }
                    else if (_playerStillTimer >= 2.5f)
                    {
                        _nanoReturningToPlayer = true;
                        if (_nanoShoutCooldown <= 0f)
                        {
                            _nanoShoutCooldown = 2.5f;
                            storyController.ShowQuestStatus("Нано: «Я первый!» — он бежит обратно к тебе!");
                        }
                    }
                }
                else
                {
                    nanoNpc.transform.position = Vector2.MoveTowards(nanoPos, playerPos, 10f * Time.deltaTime);
                    if (distToPlayer <= 2.8f)
                    {
                        _nanoRunningAway = false;
                        _nanoReturningToPlayer = false;
                        _nanoHasEscaped = false;
                        _nanoWaitHintShown = false;
                        if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
                        storyController.ShowQuestStatus("Нано: «Я первый!» — теперь иди рядом с ним к регистрации.");
                    }
                }

                return;
            }

            // Calm escort mode: Nano stays strictly inside player's FOV
            if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);

            if (distToSpot <= 1.2f)
            {
                _nanoActive = false;
                nanoNpc.SetSolidColliderEnabled(true);
                nanoNpc.CompleteQuest();
                return;
            }

            if (distToPlayer <= 4.5f)
            {
                _nanoWaitHintShown = false;
                nanoNpc.transform.position = Vector2.MoveTowards(nanoPos, spotPos, 3.6f * Time.deltaTime);
            }
            else if (!_nanoWaitHintShown)
            {
                _nanoWaitHintShown = true;
                storyController.ShowQuestStatus("Нано ждёт тебя рядом — иди вместе с ним к регистрации!");
            }
        }

        // ------------------------------------------------------------------
        // 4. DAP HILLS (3 rising hills along Dap's path to Spot_Dap)
        // ------------------------------------------------------------------
        public void StartDapHillsChallenge()
        {
            if (dapNpc == null)
            {
                return;
            }

            ClearActiveDapHill();
            Transform? regSpot = dapNpc.RegistrationSpot;
            if (regSpot == null)
            {
                dapNpc.CompleteQuest();
                return;
            }

            _dapActive = true;
            _dapHillIndex = 0;
            dapNpc.SetSolidColliderEnabled(false);

            Vector3 startPos = dapNpc.transform.position;
            Vector3 endPos = regSpot.position;

            for (int i = 0; i < DapHillCount; i++)
            {
                float frac = (i + 1f) / (DapHillCount + 1f);
                _dapHillPositions[i] = Vector3.Lerp(startPos, endPos, frac);
            }

            SpawnCurrentDapHill();
        }

        private void SpawnCurrentDapHill()
        {
            ClearActiveDapHill();

            Vector3 hillPos = _dapHillPositions[_dapHillIndex];
            _activeDapHillGo = new GameObject($"DapHill_{_dapHillIndex}", typeof(SpriteRenderer), typeof(BoxCollider2D));
            _activeDapHillGo.transform.position = hillPos;
            _activeDapHillGo.transform.localScale = new Vector3(0.22f, 0.22f, 1f);

            var sr = _activeDapHillGo.GetComponent<SpriteRenderer>();
            sr.sprite = arrowUpSprite;
            sr.color = new Color(1f, 0.62f, 0.22f, 0.95f);
            sr.sortingOrder = 5;

            var col = _activeDapHillGo.GetComponent<BoxCollider2D>();
            col.isTrigger = false;

            storyController?.ShowQuestStatus($"Дап: «Вместе мы справимся!» — подойди к холму и нажми [E] или [Пробел] ({_dapHillIndex + 1}/{DapHillCount}).");
        }

        private void ClearActiveDapHill()
        {
            if (_activeDapHillGo != null)
            {
                Destroy(_activeDapHillGo);
                _activeDapHillGo = null;
            }
        }

        private void UpdateDapHills()
        {
            if (dapNpc == null || playerTransform == null || storyController == null)
            {
                return;
            }

            if (_activeDapHillGo != null)
            {
                Vector3 hillPos = _activeDapHillGo.transform.position;
                float dapDist = Vector2.Distance(dapNpc.transform.position, hillPos);
                if (dapDist > 1.8f)
                {
                    dapNpc.transform.position = Vector2.MoveTowards(dapNpc.transform.position, hillPos, 4.2f * Time.deltaTime);
                }

                if (!storyController.IsDialogueOpen)
                {
                    float playerDist = Vector2.Distance(playerTransform.position, hillPos);
                    if (playerDist <= 3.6f && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space)))
                    {
                        ClearActiveDapHill();
                        _dapHillIndex++;

                        if (_dapHillIndex < DapHillCount)
                        {
                            SpawnCurrentDapHill();
                        }
                        else
                        {
                            storyController.ShowQuestStatus("Все холмы пройдены! Дап бежит к друзьям!");
                        }
                    }
                }
            }
            else
            {
                Transform? regSpot = dapNpc.RegistrationSpot;
                if (regSpot == null)
                {
                    _dapActive = false;
                    dapNpc.CompleteQuest();
                    return;
                }

                dapNpc.transform.position = Vector2.MoveTowards(dapNpc.transform.position, regSpot.position, 5.5f * Time.deltaTime);
                if (Vector2.Distance(dapNpc.transform.position, regSpot.position) <= 1.2f)
                {
                    _dapActive = false;
                    dapNpc.SetSolidColliderEnabled(true);
                    dapNpc.CompleteQuest();
                }
            }
        }

        // ------------------------------------------------------------------
        // Helper sprite lookup
        // ------------------------------------------------------------------
        private Sprite? GetSpriteForDir(GazeDir dir) =>
            dir switch
            {
                GazeDir.Left => arrowLeftSprite,
                GazeDir.Right => arrowRightSprite,
                GazeDir.Up => arrowUpSprite,
                _ => arrowDownSprite
            };

        private Sprite? GetSpriteForVector(Vector2 dir)
        {
            if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.y))
            {
                return dir.x < 0f ? arrowLeftSprite : arrowRightSprite;
            }

            return dir.y >= 0f ? arrowUpSprite : arrowDownSprite;
        }
    }
}
#endif

