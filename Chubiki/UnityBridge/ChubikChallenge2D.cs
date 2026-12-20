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
        private bool _plobWallActive;
        private float _plobWallSpawnTimer;
        private int _plobMonolithSerial;
        private const float PlobWallSpawnInterval = 2.0f;
        private const int MaxPlobMonoliths = 7;

        private struct FnfNote
        {
            public GameObject Go;
            public GazeDir Dir;
            public float LocalY;
        }

        // BlimGaze (Friday Night Funkin' random rhythm arrows) state
        private bool _blimActive;
        private int _blimStep;
        private int _blimTotalSteps = 6;
        private int _blimMistakes;
        private float _fnfSpawnTimer;
        private float _fnfScrollSpeed = 2.5f;
        private float _fnfSpawnInterval = 0.95f;
        private const float FnfReceptorY = 0.9f;
        private const float FnfSpawnY = -1.85f;
        private readonly List<FnfNote> _fnfNotes = new();
        private GameObject? _blimBoardGo;
        private readonly SpriteRenderer?[] _blimReceptors = new SpriteRenderer?[4];
        private readonly float[] _receptorFlashTimers = new float[4];
        private readonly Color[] _receptorFlashColors = new Color[4];
        private Vector3 _blimBaseScale = Vector3.one;
        private bool _blimScaleCached;
        private static readonly GazeDir[] FnfLaneOrder = { GazeDir.Left, GazeDir.Down, GazeDir.Up, GazeDir.Right };
        private static readonly float[] FnfLaneX = { -1.35f, -0.45f, 0.45f, 1.35f };
        private static readonly Color[] FnfLaneColors =
        {
            new Color(0.95f, 0.25f, 0.75f, 1f), // Left: magenta
            new Color(0.15f, 0.85f, 0.95f, 1f), // Down: cyan
            new Color(0.25f, 0.92f, 0.35f, 1f), // Up: lime
            new Color(1.00f, 0.42f, 0.18f, 1f)  // Right: orange-red
        };
        private static readonly Color FnfReceptorBaseColor = new Color(0.55f, 0.55f, 0.62f, 0.65f);
        private readonly string[] _blimLines =
        {
            "Смотри туда!",
            "Я же тебе показываю!",
            "Смотри куда я смотрю!"
        };

        // NanoEscort / NanoRunAway state
        private bool _nanoActive;
        private bool _nanoRunningAway;
        private bool _nanoHasEscaped;
        private float _nanoEscapeTimer;
        private GameObject? _nanoArrowGo;
        private SpriteRenderer? _nanoArrowSr;
        private bool _nanoWaitHintShown;

        // DapHills state
        private bool _dapActive;
        private int _dapHillIndex;
        private const int DapHillCount = 3;
        private readonly Vector3[] _dapHillPositions = new Vector3[DapHillCount];
        private GameObject? _activeDapHillGo;
        private Vector3 _dapBaseScale = Vector3.one;
        private bool _dapScaleCached;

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

            if (_plobWallActive) UpdatePlobWall();
            if (_blimActive) UpdateBlimGaze();
            if (_nanoActive) UpdateNanoEscort();
            if (_dapActive) UpdateDapHills();
        }

        // ------------------------------------------------------------------
        // 1. PLOB WALL (spawns tall blue monolith copies near the player,
        //    blocking the road toward Plob until the player talks to him again)
        // ------------------------------------------------------------------
        public void SpawnPlobWall()
        {
            ClearPlobWall();
            if (plobNpc == null)
            {
                return;
            }

            Vector3 basePos = plobNpc.transform.position;

            // Push player back to the right so they weave around Plob's monoliths
            if (playerTransform != null)
            {
                Vector3 pushed = basePos + new Vector3(7.5f, 0f, 0f);
                playerTransform.position = new Vector3(
                    Mathf.Clamp(pushed.x, -20f, 20f),
                    Mathf.Clamp(pushed.y, -20f, 20f),
                    playerTransform.position.z);
            }

            Vector3[] initialOffsets =
            {
                new Vector3(3.4f, 1.3f, 0f),
                new Vector3(3.4f, -1.3f, 0f)
            };

            for (int i = 0; i < initialOffsets.Length; i++)
            {
                Vector3 candidate = basePos + initialOffsets[i];
                candidate = new Vector3(
                    Mathf.Clamp(candidate.x, -20f, 20f),
                    Mathf.Clamp(candidate.y, -20f, 20f),
                    basePos.z);

                if (IsValidMonolithPos(candidate, basePos))
                {
                    CreatePlobMonolith(candidate);
                }
            }

            _plobWallActive = true;
            _plobWallSpawnTimer = 1.3f;

            if (storyController != null)
            {
                storyController.ShowQuestStatus("Плоб обиделся и ставит монолиты из своих копий на твоём пути! Обойди их, подойди к Плобу и нажми [E].");
            }
        }

        private void UpdatePlobWall()
        {
            if (storyController == null || storyController.IsDialogueOpen || plobNpc == null || playerTransform == null)
            {
                return;
            }

            Vector3 playerPos = playerTransform.position;
            Vector3 plobPos = plobNpc.transform.position;

            // Pause spawning once the player gets close enough to press [E]
            if (Vector2.Distance(playerPos, plobPos) <= 2.6f)
            {
                return;
            }

            _plobWallSpawnTimer -= Time.deltaTime;
            if (_plobWallSpawnTimer > 0f)
            {
                return;
            }

            _plobWallSpawnTimer = PlobWallSpawnInterval;

            Vector2 toPlob = (Vector2)(plobPos - playerPos);
            if (toPlob.sqrMagnitude < 0.001f)
            {
                toPlob = Vector2.left;
            }

            toPlob.Normalize();
            Vector2 perp = new Vector2(-toPlob.y, toPlob.x);

            for (int attempt = 0; attempt < 6; attempt++)
            {
                float forwardDist = Random.Range(2.4f, 3.8f);
                float lateralOffset = Random.Range(-2.2f, 2.2f);
                Vector3 raw = playerPos + (Vector3)(toPlob * forwardDist + perp * lateralOffset);
                Vector3 candidate = new Vector3(
                    Mathf.Clamp(raw.x, -20f, 20f),
                    Mathf.Clamp(raw.y, -20f, 20f),
                    plobPos.z);

                if (!IsValidMonolithPos(candidate, plobPos))
                {
                    continue;
                }

                CreatePlobMonolith(candidate);
                break;
            }
        }

        private bool IsValidMonolithPos(Vector3 candidate, Vector3 plobPos)
        {
            if (Vector2.Distance(candidate, plobPos) < 2.2f)
            {
                return false;
            }

            if (playerTransform != null && Vector2.Distance(candidate, playerTransform.position) < 1.9f)
            {
                return false;
            }

            return true;
        }

        private void CreatePlobMonolith(Vector3 pos)
        {
            while (_plobWallObjects.Count >= MaxPlobMonoliths)
            {
                GameObject oldest = _plobWallObjects[0];
                _plobWallObjects.RemoveAt(0);
                if (oldest != null)
                {
                    Destroy(oldest);
                }
            }

            var copyGo = new GameObject($"PlobMonolith_{_plobMonolithSerial++}", typeof(SpriteRenderer), typeof(BoxCollider2D));
            copyGo.transform.position = pos;
            copyGo.transform.localScale = new Vector3(0.16f, 0.22f, 1f);

            var sr = copyGo.GetComponent<SpriteRenderer>();
            sr.sprite = plobCopySprite;
            sr.color = new Color(0.50f, 0.72f, 1f, 0.96f);
            sr.sortingOrder = 4;

            var col = copyGo.GetComponent<BoxCollider2D>();
            col.isTrigger = false;

            _plobWallObjects.Add(copyGo);
        }

        public void ClearPlobWall()
        {
            _plobWallActive = false;
            for (int i = 0; i < _plobWallObjects.Count; i++)
            {
                if (_plobWallObjects[i] != null)
                {
                    Destroy(_plobWallObjects[i]);
                }
            }

            _plobWallObjects.Clear();
        }

        public void ResetAllChallenges()
        {
            ClearPlobWall();
            ClearActiveDapHill();

            _blimActive = false;
            _blimStep = 0;
            _blimMistakes = 0;
            ClearFnfNotes();
            if (_blimBoardGo != null) _blimBoardGo.SetActive(false);
            if (blimNpc != null)
            {
                if (_blimScaleCached) blimNpc.transform.localScale = _blimBaseScale;
                blimNpc.SetSolidColliderEnabled(true);
            }
            if (storyController != null) storyController.SetChallengeMovementLock(false);

            _nanoActive = false;
            _nanoRunningAway = false;
            _nanoHasEscaped = false;
            _nanoEscapeTimer = 0f;
            _nanoWaitHintShown = false;
            if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
            if (nanoNpc != null) nanoNpc.SetSolidColliderEnabled(true);

            _dapActive = false;
            _dapHillIndex = 0;
            if (dapNpc != null)
            {
                if (_dapScaleCached) dapNpc.transform.localScale = _dapBaseScale;
                dapNpc.SetSolidColliderEnabled(true);
            }
        }

        // ------------------------------------------------------------------
        // 2. BLIM GAZE (Friday Night Funkin' random rhythm arrows)
        // ------------------------------------------------------------------
        public void StartBlimGazeChallenge()
        {
            if (blimNpc == null)
            {
                return;
            }

            if (!_blimScaleCached)
            {
                _blimBaseScale = blimNpc.transform.localScale;
                _blimScaleCached = true;
            }

            ClearFnfNotes();
            _blimActive = true;
            _blimStep = 0;
            _blimMistakes = 0;
            _fnfSpawnTimer = 0.25f;

            DifficultyLevel level = storyController != null && storyController.Engine != null
                ? storyController.Engine.Difficulty.Level
                : DifficultyLevel.Medium;

            switch (level)
            {
                case DifficultyLevel.Easy:
                    _blimTotalSteps = 5;
                    _fnfScrollSpeed = 2.0f;
                    _fnfSpawnInterval = 1.15f;
                    break;
                case DifficultyLevel.Hard:
                    _blimTotalSteps = 7;
                    _fnfScrollSpeed = 3.0f;
                    _fnfSpawnInterval = 0.80f;
                    break;
                default:
                    _blimTotalSteps = 6;
                    _fnfScrollSpeed = 2.5f;
                    _fnfSpawnInterval = 0.95f;
                    break;
            }

            EnsureBlimBoard();
            if (_blimBoardGo != null)
            {
                _blimBoardGo.SetActive(true);
                _blimBoardGo.transform.position = blimNpc.transform.position + new Vector3(0f, 2.3f, 0f);
            }

            if (storyController != null)
            {
                storyController.SetChallengeMovementLock(true);
                storyController.ShowQuestStatus($"Блим (ритм): нажимай WASD / стрелки, когда нота дойдёт до верхнего ряда! (0/{_blimTotalSteps})");
            }
        }

        private void EnsureBlimBoard()
        {
            if (_blimBoardGo != null)
            {
                return;
            }

            _blimBoardGo = new GameObject("BlimFnfBoard");
            for (int i = 0; i < 4; i++)
            {
                var receptor = new GameObject($"Receptor_{FnfLaneOrder[i]}", typeof(SpriteRenderer));
                receptor.transform.SetParent(_blimBoardGo.transform, worldPositionStays: false);
                receptor.transform.localPosition = new Vector3(FnfLaneX[i], FnfReceptorY, 0f);
                receptor.transform.localScale = new Vector3(0.11f, 0.11f, 1f);

                var sr = receptor.GetComponent<SpriteRenderer>();
                sr.sprite = GetSpriteForDir(FnfLaneOrder[i]);
                sr.color = FnfReceptorBaseColor;
                sr.sortingOrder = 10;
                _blimReceptors[i] = sr;
            }
        }

        private void SpawnRandomFnfNote()
        {
            if (_blimBoardGo == null)
            {
                return;
            }

            int lane = Random.Range(0, 4);
            GazeDir dir = FnfLaneOrder[lane];

            var noteGo = new GameObject($"FnfNote_{dir}", typeof(SpriteRenderer));
            noteGo.transform.SetParent(_blimBoardGo.transform, worldPositionStays: false);
            noteGo.transform.localPosition = new Vector3(FnfLaneX[lane], FnfSpawnY, 0f);
            noteGo.transform.localScale = new Vector3(0.105f, 0.105f, 1f);

            var sr = noteGo.GetComponent<SpriteRenderer>();
            sr.sprite = GetSpriteForDir(dir);
            sr.color = FnfLaneColors[lane];
            sr.sortingOrder = 11;

            _fnfNotes.Add(new FnfNote
            {
                Go = noteGo,
                Dir = dir,
                LocalY = FnfSpawnY
            });
        }

        private void ClearFnfNotes()
        {
            for (int i = 0; i < _fnfNotes.Count; i++)
            {
                if (_fnfNotes[i].Go != null)
                {
                    Destroy(_fnfNotes[i].Go);
                }
            }

            _fnfNotes.Clear();
        }

        private void TriggerReceptorFlash(int laneIndex, Color color)
        {
            if (laneIndex < 0 || laneIndex >= 4)
            {
                return;
            }

            _receptorFlashTimers[laneIndex] = 0.22f;
            _receptorFlashColors[laneIndex] = color;
        }

        private static int GetLaneIndex(GazeDir dir)
        {
            for (int i = 0; i < FnfLaneOrder.Length; i++)
            {
                if (FnfLaneOrder[i] == dir) return i;
            }

            return 0;
        }

        private void UpdateBlimGaze()
        {
            if (blimNpc == null || storyController == null)
            {
                return;
            }

            if (_blimBoardGo != null)
            {
                _blimBoardGo.transform.position = blimNpc.transform.position + new Vector3(0f, 2.3f, 0f);
            }

            // Update receptor flash & pop feedback
            for (int i = 0; i < 4; i++)
            {
                SpriteRenderer? rec = _blimReceptors[i];
                if (rec == null) continue;

                if (_receptorFlashTimers[i] > 0f)
                {
                    _receptorFlashTimers[i] -= Time.deltaTime;
                    float ratio = Mathf.Clamp01(_receptorFlashTimers[i] / 0.22f);
                    rec.color = Color.Lerp(FnfReceptorBaseColor, _receptorFlashColors[i], ratio);
                    float s = 0.11f + 0.03f * ratio;
                    rec.transform.localScale = new Vector3(s, s, 1f);
                }
                else
                {
                    rec.color = FnfReceptorBaseColor;
                    rec.transform.localScale = new Vector3(0.11f, 0.11f, 1f);
                }
            }

            if (storyController.IsDialogueOpen)
            {
                return;
            }

            // Subtle rhythm bob on Blim synced to the beat
            if (_blimScaleCached)
            {
                float beat = Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI / Mathf.Max(0.4f, _fnfSpawnInterval)));
                float sy = 1f + beat * 0.07f;
                float sx = 1f - beat * 0.05f;
                blimNpc.transform.localScale = new Vector3(_blimBaseScale.x * sx, _blimBaseScale.y * sy, _blimBaseScale.z);
            }

            // Spawn random notes at difficulty interval
            _fnfSpawnTimer -= Time.deltaTime;
            if (_fnfSpawnTimer <= 0f)
            {
                _fnfSpawnTimer = _fnfSpawnInterval;
                SpawnRandomFnfNote();
            }

            int patienceLimit = storyController.Engine != null
                ? storyController.Engine.Difficulty.PatienceLimit
                : 4;

            // Scroll notes upward and detect misses past the top receptor
            for (int i = _fnfNotes.Count - 1; i >= 0; i--)
            {
                FnfNote note = _fnfNotes[i];
                if (note.Go == null)
                {
                    _fnfNotes.RemoveAt(i);
                    continue;
                }

                note.LocalY += _fnfScrollSpeed * Time.deltaTime;
                Vector3 lp = note.Go.transform.localPosition;
                note.Go.transform.localPosition = new Vector3(lp.x, note.LocalY, lp.z);
                _fnfNotes[i] = note;

                if (note.LocalY > FnfReceptorY + 0.82f)
                {
                    int missLane = GetLaneIndex(note.Dir);
                    Destroy(note.Go);
                    _fnfNotes.RemoveAt(i);
                    TriggerReceptorFlash(missLane, new Color(0.95f, 0.20f, 0.28f, 1f));
                    RegisterBlimMistake(patienceLimit, "Пропуск!");
                    if (!_blimActive) return;
                }
            }

            GazeDir? pressed = ReadDirectionKeyDown();
            if (!pressed.HasValue)
            {
                return;
            }

            int laneIdx = GetLaneIndex(pressed.Value);
            int bestIndex = -1;
            float bestDist = float.MaxValue;

            for (int i = 0; i < _fnfNotes.Count; i++)
            {
                if (_fnfNotes[i].Dir != pressed.Value) continue;
                float d = Mathf.Abs(_fnfNotes[i].LocalY - FnfReceptorY);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIndex = i;
                }
            }

            if (bestIndex >= 0 && bestDist <= 0.78f)
            {
                GameObject hitGo = _fnfNotes[bestIndex].Go;
                _fnfNotes.RemoveAt(bestIndex);
                if (hitGo != null) Destroy(hitGo);

                TriggerReceptorFlash(laneIdx, FnfLaneColors[laneIdx]);
                _blimStep++;

                if (_blimStep >= _blimTotalSteps)
                {
                    _blimActive = false;
                    ClearFnfNotes();
                    if (_blimBoardGo != null) _blimBoardGo.SetActive(false);
                    if (_blimScaleCached) blimNpc.transform.localScale = _blimBaseScale;
                    storyController.SetChallengeMovementLock(false);
                    blimNpc.CompleteQuest();
                }
                else
                {
                    string rating = bestDist <= 0.28f ? "Идеально!" : "Хорошо!";
                    string line = _blimLines[_blimStep % _blimLines.Length];
                    storyController.ShowQuestStatus($"{rating} Блим: «{line}» ({_blimStep}/{_blimTotalSteps})");
                }
            }
            else
            {
                TriggerReceptorFlash(laneIdx, new Color(0.95f, 0.20f, 0.28f, 1f));
                RegisterBlimMistake(patienceLimit, "Мимо!");
            }
        }

        private void RegisterBlimMistake(int patienceLimit, string prefix)
        {
            if (blimNpc == null || storyController == null)
            {
                return;
            }

            _blimMistakes++;
            storyController.ApplyChallengeMoodPenalty(-8, blimNpc.ChubikId);

            // If mood reached 0, StoryController already triggered defeat & ResetAllChallenges()
            if (!_blimActive)
            {
                return;
            }

            if (_blimMistakes >= patienceLimit)
            {
                _blimStep = 0;
                _blimMistakes = 0;
                ClearFnfNotes();
                _fnfSpawnTimer = 0.6f;
                storyController.ShowQuestStatus($"Блим надулся! Сбился с ритма — пробуй снова (0/{_blimTotalSteps}).");
            }
            else
            {
                storyController.ShowQuestStatus($"{prefix} Блим обиделся ({_blimMistakes}/{patienceLimit}).");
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
        // 3. NANO ESCORT / RUN AWAY (simple catchable chase)
        //    - Escort (false): Nano stays strictly inside player's FOV
        //    - RunAway (true): Nano runs away slower than player; catch him!
        // ------------------------------------------------------------------
        public void StartNanoEscortChallenge(bool startWithRunAway)
        {
            if (nanoNpc == null)
            {
                return;
            }

            _nanoActive = true;
            _nanoRunningAway = startWithRunAway;
            _nanoHasEscaped = false;
            _nanoEscapeTimer = 0f;
            _nanoWaitHintShown = false;
            nanoNpc.SetSolidColliderEnabled(false);

            EnsureNanoArrow();

            if (_nanoRunningAway)
            {
                if (storyController != null)
                {
                    storyController.ShowQuestStatus("Нано убегает! Догони его по стрелке!");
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

            Vector3 nanoPos = nanoNpc.transform.position;
            Vector3 playerPos = playerTransform.position;
            Vector3 spotPos = regSpot.position;

            float distToPlayer = Vector2.Distance(nanoPos, playerPos);
            float distToSpot = Vector2.Distance(nanoPos, spotPos);

            if (_nanoRunningAway)
            {
                if (_nanoArrowGo != null && _nanoArrowSr != null)
                {
                    _nanoArrowGo.SetActive(true);
                    _nanoArrowGo.transform.position = playerPos + new Vector3(0f, 1.8f, 0f);
                    Vector2 trackerDir = (nanoPos - playerPos).normalized;
                    _nanoArrowSr.sprite = GetSpriteForVector(trackerDir);
                }

                // Simple catchable flee: slower than player (4.6 vs 6.0), curves gently inward near bounds
                Vector2 fleeDir = (Vector2)(nanoPos - playerPos);
                if (fleeDir.sqrMagnitude < 0.001f)
                {
                    fleeDir = Vector2.right;
                }
                else
                {
                    fleeDir.Normalize();
                }

                if (Mathf.Abs(nanoPos.x) > 17f || Mathf.Abs(nanoPos.y) > 17f)
                {
                    Vector2 toCenter = (-((Vector2)nanoPos)).normalized;
                    fleeDir = (fleeDir * 0.45f + toCenter * 0.55f).normalized;
                }

                Vector3 nextPos = nanoPos + (Vector3)(fleeDir * (4.6f * Time.deltaTime));
                nextPos.x = Mathf.Clamp(nextPos.x, -19.5f, 19.5f);
                nextPos.y = Mathf.Clamp(nextPos.y, -19.5f, 19.5f);
                nanoNpc.transform.position = nextPos;

                _nanoEscapeTimer += Time.deltaTime;
                if (_nanoEscapeTimer >= 0.8f || distToPlayer >= 4.5f)
                {
                    _nanoHasEscaped = true;
                }

                if (_nanoHasEscaped && Vector2.Distance(nextPos, playerPos) <= 2.6f)
                {
                    _nanoRunningAway = false;
                    _nanoHasEscaped = false;
                    _nanoWaitHintShown = false;
                    if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
                    storyController.ShowQuestStatus("Ты догнал Нано! Теперь иди рядом с ним к регистрации.");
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
            if (!_dapScaleCached)
            {
                _dapBaseScale = dapNpc.transform.localScale;
                _dapScaleCached = true;
            }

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
                    ApplyDapBounce();
                }
                else if (_dapScaleCached)
                {
                    dapNpc.transform.localScale = _dapBaseScale;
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
                ApplyDapBounce();
                if (Vector2.Distance(dapNpc.transform.position, regSpot.position) <= 1.2f)
                {
                    _dapActive = false;
                    if (_dapScaleCached) dapNpc.transform.localScale = _dapBaseScale;
                    dapNpc.SetSolidColliderEnabled(true);
                    dapNpc.CompleteQuest();
                }
            }
        }

        private void ApplyDapBounce()
        {
            if (dapNpc == null || !_dapScaleCached)
            {
                return;
            }

            float wave = Mathf.Sin(Time.time * 10f);
            float scaleY = 1f + wave * 0.10f;
            float scaleX = 1f - wave * 0.08f;
            dapNpc.transform.localScale = new Vector3(_dapBaseScale.x * scaleX, _dapBaseScale.y * scaleY, _dapBaseScale.z);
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

