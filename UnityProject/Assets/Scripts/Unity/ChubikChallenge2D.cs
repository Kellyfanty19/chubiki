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
        [SerializeField] private Sprite? hillSprite;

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
        private const float FnfReceptorY = 1.35f;
        private const float FnfSpawnY = -1.65f;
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

        private struct DapHillInstance
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public BoxCollider2D Col;
            public Vector3 BasePos;
            public float TargetScale;
            public float Age;
            public float Lifetime;
            public bool PoppingOut;
            public float PopTimer;
        }

        // DapHills state (holms.png emerging dynamically ~3/sec in camera view)
        private bool _dapActive;
        private readonly List<DapHillInstance> _dapHills = new();
        private float _dapHillSpawnTimer;
        private int _dapHillsCleared;
        private int _dapHillSerial;
        private const float DapHillSpawnInterval = 0.33f;
        private const int MaxActiveDapHills = 10;
        private const float DapHillRiseDuration = 0.30f;
        private const float DapHillSinkDuration = 0.35f;
        private const float DapHillPopOutDuration = 0.18f;
        private Vector3 _dapBaseScale = Vector3.one;
        private bool _dapScaleCached;

        private void Awake()
        {
            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

#if UNITY_EDITOR
            if (hillSprite == null)
            {
                Object[] assets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Sprites/holms.png");
                for (int i = 0; i < assets.Length; i++)
                {
                    if (assets[i] is Sprite s)
                    {
                        hillSprite = s;
                        break;
                    }
                }
            }
#endif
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
                storyController.SetChallengeFocusHud(true, hideMinimap: false);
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

            if (!_blimActive && !_nanoActive && !_dapActive && storyController != null)
            {
                storyController.SetChallengeFocusHud(false);
            }
        }

        public void ResetAllChallenges()
        {
            ClearPlobWall();
            ClearAllDapHills();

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

            _nanoActive = false;
            _nanoRunningAway = false;
            _nanoHasEscaped = false;
            _nanoEscapeTimer = 0f;
            _nanoWaitHintShown = false;
            if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
            if (nanoNpc != null) nanoNpc.SetSolidColliderEnabled(true);

            _dapActive = false;
            _dapHillSpawnTimer = 0f;
            _dapHillsCleared = 0;
            if (dapNpc != null)
            {
                if (_dapScaleCached) dapNpc.transform.localScale = _dapBaseScale;
                dapNpc.SetSolidColliderEnabled(true);
            }

            if (storyController != null)
            {
                storyController.SetChallengeMovementLock(false);
                storyController.SetChallengeFocusHud(false);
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
                _blimBoardGo.transform.position = GetFnfBoardWorldPosition();
            }

            if (storyController != null)
            {
                storyController.SetChallengeFocusHud(true, hideMinimap: true);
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
                _blimBoardGo.transform.position = GetFnfBoardWorldPosition();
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
                    storyController.SetChallengeFocusHud(false);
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

        private Vector3 GetFnfBoardWorldPosition()
        {
            Camera? cam = Camera.main;
            if (cam != null)
            {
                return new Vector3(cam.transform.position.x, cam.transform.position.y + 0.35f, 0f);
            }

            if (playerTransform != null)
            {
                return new Vector3(playerTransform.position.x, playerTransform.position.y + 0.35f, 0f);
            }

            if (blimNpc != null)
            {
                return blimNpc.transform.position + new Vector3(0f, 1.4f, 0f);
            }

            return Vector3.zero;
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
                    storyController.SetChallengeFocusHud(true, hideMinimap: false);
                    storyController.ShowQuestStatus("Нано убегает! Догони его по стрелке!");
                }
            }
            else
            {
                if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
                if (storyController != null)
                {
                    storyController.SetChallengeFocusHud(true, hideMinimap: false);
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
                storyController.SetChallengeFocusHud(false);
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
        // 4. DAP HILLS (holms.png rising from underground ~3/sec in view)
        // ------------------------------------------------------------------
        public void StartDapHillsChallenge()
        {
            if (dapNpc == null)
            {
                return;
            }

            ClearAllDapHills();
            Transform? regSpot = dapNpc.RegistrationSpot;
            if (regSpot == null)
            {
                dapNpc.CompleteQuest();
                return;
            }

            _dapActive = true;
            _dapHillSpawnTimer = 0.10f;
            _dapHillsCleared = 0;

            if (!_dapScaleCached)
            {
                _dapBaseScale = dapNpc.transform.localScale;
                _dapScaleCached = true;
            }

            dapNpc.SetSolidColliderEnabled(false);

            if (storyController != null)
            {
                storyController.SetChallengeFocusHud(true, hideMinimap: false);
                storyController.ShowQuestStatus("Дап: «Вместе мы справимся!» — холмы выходят из-под земли! Обходи или расчищай на [E / Пробел] и веди Дапа к друзьям!");
            }
        }

        private void ClearAllDapHills()
        {
            for (int i = 0; i < _dapHills.Count; i++)
            {
                if (_dapHills[i].Go != null)
                {
                    Destroy(_dapHills[i].Go);
                }
            }

            _dapHills.Clear();
        }

        private void SpawnRandomVisibleHill()
        {
            if (_dapHills.Count >= MaxActiveDapHills || playerTransform == null || dapNpc == null)
            {
                return;
            }

            float minX;
            float maxX;
            float minY;
            float maxY;

            Camera? cam = Camera.main;
            if (cam != null && cam.orthographic)
            {
                float halfH = cam.orthographicSize;
                float halfW = halfH * cam.aspect;
                Vector3 camPos = cam.transform.position;
                minX = Mathf.Max(-20f, camPos.x - halfW + 1.3f);
                maxX = Mathf.Min(20f, camPos.x + halfW - 1.3f);
                minY = Mathf.Max(-20f, camPos.y - halfH + 1.3f);
                maxY = Mathf.Min(20f, camPos.y + halfH - 1.3f);
            }
            else
            {
                Vector3 p = playerTransform.position;
                minX = Mathf.Max(-20f, p.x - 7.5f);
                maxX = Mathf.Min(20f, p.x + 7.5f);
                minY = Mathf.Max(-20f, p.y - 4.2f);
                maxY = Mathf.Min(20f, p.y + 4.2f);
            }

            if (minX >= maxX || minY >= maxY)
            {
                return;
            }

            Vector3 chosen = Vector3.zero;
            bool found = false;

            for (int attempt = 0; attempt < 6; attempt++)
            {
                Vector3 candidate = new Vector3(
                    Random.Range(minX, maxX),
                    Random.Range(minY, maxY),
                    0f);

                if (Vector2.Distance(candidate, playerTransform.position) < 2.2f)
                {
                    continue;
                }

                if (Vector2.Distance(candidate, dapNpc.transform.position) < 1.8f)
                {
                    continue;
                }

                bool overlaps = false;
                for (int j = 0; j < _dapHills.Count; j++)
                {
                    if (_dapHills[j].Go != null && Vector2.Distance(candidate, _dapHills[j].BasePos) < 1.9f)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps)
                {
                    chosen = candidate;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return;
            }

            float targetScale = Random.Range(0.13f, 0.19f);
            var go = new GameObject($"DapHill_{_dapHillSerial++}", typeof(SpriteRenderer), typeof(BoxCollider2D));
            go.transform.position = chosen + new Vector3(0f, -0.55f, 0f);
            go.transform.localScale = new Vector3(targetScale * 1.15f, 0.01f, 1f);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = hillSprite != null ? hillSprite : arrowUpSprite;
            float tintShift = Random.Range(0.90f, 1.04f);
            sr.color = new Color(Mathf.Clamp01(tintShift), Mathf.Clamp01(tintShift * 1.02f), Mathf.Clamp01(tintShift * 0.96f), 0.25f);
            sr.sortingOrder = 5;

            var col = go.GetComponent<BoxCollider2D>();
            col.isTrigger = false;
            col.enabled = false;

            _dapHills.Add(new DapHillInstance
            {
                Go = go,
                Sr = sr,
                Col = col,
                BasePos = chosen,
                TargetScale = targetScale,
                Age = 0f,
                Lifetime = Random.Range(2.1f, 2.7f),
                PoppingOut = false,
                PopTimer = 0f
            });
        }

        private void UpdateDapHills()
        {
            if (dapNpc == null || playerTransform == null || storyController == null)
            {
                return;
            }

            Transform? regSpot = dapNpc.RegistrationSpot;
            if (regSpot == null)
            {
                _dapActive = false;
                ClearAllDapHills();
                storyController.SetChallengeFocusHud(false);
                dapNpc.CompleteQuest();
                return;
            }

            // Spawn ~3 hills per second inside visible camera bounds
            if (!storyController.IsDialogueOpen)
            {
                _dapHillSpawnTimer -= Time.deltaTime;
                if (_dapHillSpawnTimer <= 0f)
                {
                    _dapHillSpawnTimer = DapHillSpawnInterval;
                    SpawnRandomVisibleHill();
                }
            }

            // Animate emerging/sinking/popped hills
            for (int i = _dapHills.Count - 1; i >= 0; i--)
            {
                DapHillInstance hill = _dapHills[i];
                if (hill.Go == null)
                {
                    _dapHills.RemoveAt(i);
                    continue;
                }

                if (hill.PoppingOut)
                {
                    hill.PopTimer += Time.deltaTime;
                    float t = Mathf.Clamp01(hill.PopTimer / DapHillPopOutDuration);
                    float inv = 1f - t;
                    hill.Go.transform.position = hill.BasePos + new Vector3(0f, -0.55f * t, 0f);
                    hill.Go.transform.localScale = new Vector3(hill.TargetScale * (1f + 0.15f * t), Mathf.Max(0.01f, hill.TargetScale * inv), 1f);
                    if (hill.Sr != null)
                    {
                        Color c = hill.Sr.color;
                        c.a = inv;
                        hill.Sr.color = c;
                    }

                    if (hill.PopTimer >= DapHillPopOutDuration)
                    {
                        Destroy(hill.Go);
                        _dapHills.RemoveAt(i);
                    }
                    else
                    {
                        _dapHills[i] = hill;
                    }

                    continue;
                }

                hill.Age += Time.deltaTime;
                if (hill.Age >= hill.Lifetime)
                {
                    Destroy(hill.Go);
                    _dapHills.RemoveAt(i);
                    continue;
                }

                if (hill.Age < DapHillRiseDuration)
                {
                    float t = Mathf.Clamp01(hill.Age / DapHillRiseDuration);
                    float ease = 1f - (1f - t) * (1f - t);
                    float squashX = Mathf.Lerp(1.15f, 1.0f, ease);
                    float riseY = Mathf.Lerp(-0.55f, 0f, ease);
                    hill.Go.transform.position = hill.BasePos + new Vector3(0f, riseY, 0f);
                    hill.Go.transform.localScale = new Vector3(hill.TargetScale * squashX, Mathf.Max(0.01f, hill.TargetScale * ease), 1f);
                    if (hill.Sr != null)
                    {
                        Color c = hill.Sr.color;
                        c.a = Mathf.Lerp(0.25f, 1f, ease);
                        hill.Sr.color = c;
                    }

                    if (hill.Col != null)
                    {
                        hill.Col.enabled = t >= 0.35f;
                    }
                }
                else if (hill.Age >= hill.Lifetime - DapHillSinkDuration)
                {
                    float t = Mathf.Clamp01((hill.Age - (hill.Lifetime - DapHillSinkDuration)) / DapHillSinkDuration);
                    float inv = 1f - t;
                    hill.Go.transform.position = hill.BasePos + new Vector3(0f, -0.55f * t, 0f);
                    hill.Go.transform.localScale = new Vector3(hill.TargetScale * Mathf.Lerp(1.0f, 1.12f, t), Mathf.Max(0.01f, hill.TargetScale * inv), 1f);
                    if (hill.Sr != null)
                    {
                        Color c = hill.Sr.color;
                        c.a = inv;
                        hill.Sr.color = c;
                    }

                    if (hill.Col != null)
                    {
                        hill.Col.enabled = false;
                    }
                }
                else
                {
                    hill.Go.transform.position = hill.BasePos;
                    hill.Go.transform.localScale = new Vector3(hill.TargetScale, hill.TargetScale, 1f);
                    if (hill.Sr != null)
                    {
                        Color c = hill.Sr.color;
                        c.a = 1f;
                        hill.Sr.color = c;
                    }

                    if (hill.Col != null)
                    {
                        hill.Col.enabled = true;
                    }
                }

                _dapHills[i] = hill;
            }

            // Player clears the nearest visible hill with [E] or [Space]
            if (!storyController.IsDialogueOpen && !storyController.WasDialogueClosedThisFrame && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space)))
            {
                int nearestIndex = -1;
                float nearestDist = 4.2f;
                Vector3 playerPos = playerTransform.position;

                for (int i = 0; i < _dapHills.Count; i++)
                {
                    if (_dapHills[i].PoppingOut || _dapHills[i].Go == null)
                    {
                        continue;
                    }

                    float d = Vector2.Distance(playerPos, _dapHills[i].BasePos);
                    if (d <= nearestDist)
                    {
                        nearestDist = d;
                        nearestIndex = i;
                    }
                }

                if (nearestIndex >= 0)
                {
                    DapHillInstance hit = _dapHills[nearestIndex];
                    hit.PoppingOut = true;
                    hit.PopTimer = 0f;
                    if (hit.Col != null) hit.Col.enabled = false;
                    _dapHills[nearestIndex] = hit;
                    _dapHillsCleared++;
                    storyController.ShowQuestStatus($"Дап: «Вместе мы справимся!» — холм расчищен ({_dapHillsCleared})! Веди Дапа к друзьям!");
                }
            }

            // Move Dap toward Spot_Dap when player is nearby and no hill blocks directly ahead
            Vector3 dapPos = dapNpc.transform.position;
            Vector3 spotPos = regSpot.position;

            if (Vector2.Distance(dapPos, spotPos) <= 1.2f)
            {
                _dapActive = false;
                ClearAllDapHills();
                if (_dapScaleCached) dapNpc.transform.localScale = _dapBaseScale;
                dapNpc.SetSolidColliderEnabled(true);
                storyController.SetChallengeFocusHud(false);
                dapNpc.CompleteQuest();
                return;
            }

            float distToPlayer = Vector2.Distance(dapPos, playerTransform.position);
            Vector2 dirToSpot = ((Vector2)(spotPos - dapPos)).normalized;
            bool blockedByHill = false;

            for (int i = 0; i < _dapHills.Count; i++)
            {
                DapHillInstance hill = _dapHills[i];
                if (hill.PoppingOut || hill.Go == null || hill.Col == null || !hill.Col.enabled)
                {
                    continue;
                }

                Vector2 toHill = (Vector2)(hill.BasePos - dapPos);
                if (toHill.magnitude < 1.85f && Vector2.Dot(toHill.normalized, dirToSpot) > 0.35f)
                {
                    blockedByHill = true;
                    break;
                }
            }

            if (distToPlayer <= 7.0f && !blockedByHill)
            {
                dapNpc.transform.position = Vector2.MoveTowards(dapPos, spotPos, 3.2f * Time.deltaTime);
            }

            ApplyDapBounce();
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

