#if UNITY_5_3_OR_NEWER
#nullable enable
using System.Collections.Generic;
using Chubiki.Models;
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Управляет всеми 4 пространственными испытаниями Чубиков:
    /// 1) Плоб (PlobWall) — твёрдые синие монолиты-копии перед игроком, пока не пообещаешь принести бабочку;
    /// 2) Блим (BlimGaze) — ритм-игра в стиле Friday Night Funkin’ (случайные стрелки по 4 цветным дорожкам);
    /// 3) Нано (NanoEscort / NanoRunAway) — спокойное сопровождение или погоня со стрелкой-трекером;
    /// 4) Дап (DapHills) — холмы holms.png, вылезающие из-под земли (~3/сек), обход или расчистка [E / Пробел].
    /// Использует Object Pooling для нот Блима и холмов Дапа и плавное сглаживание скорости без рывков.
    /// </summary>
    public class ChubikChallenge2D : MonoBehaviour
    {
        private enum GazeDir { Left = 0, Right = 1, Up = 2, Down = 3 }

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

        // 1. Плоб: динамические монолиты-копии
        private readonly List<GameObject> _plobWallObjects = new();
        private bool _plobWallActive;
        private float _plobWallSpawnTimer, _plobSpawnInterval = 2.5f;
        private int _plobMonolithSerial, _plobMaxMonoliths = 6;

        // 2. Блим: ритм-игра Friday Night Funkin' с пулом нот
        private struct FnfNote { public GameObject Go; public GazeDir Dir; public float LocalY; }
        private bool _blimActive, _blimScaleCached;
        private int _blimStep, _blimTotalSteps = 6, _blimMistakes, _blimMissPenalty = -8, _lastFnfLane = -1, _sameLaneStreak;
        private float _fnfSpawnTimer, _fnfScrollSpeed = 2.5f, _fnfSpawnInterval = 0.95f, _fnfIntervalJitter = 0.18f, _fnfBurstChance = 0.20f;
        private const float FnfReceptorY = 1.35f, FnfSpawnY = -1.65f;
        private readonly List<FnfNote> _fnfNotes = new();
        private readonly Stack<GameObject> _fnfNotePool = new();
        private GameObject? _blimBoardGo;
        private readonly SpriteRenderer?[] _blimReceptors = new SpriteRenderer?[4];
        private readonly float[] _receptorFlashTimers = new float[4];
        private readonly Color[] _receptorFlashColors = new Color[4];
        private Vector3 _blimBaseScale = Vector3.one;

        private static readonly GazeDir[] FnfLaneOrder = { GazeDir.Left, GazeDir.Down, GazeDir.Up, GazeDir.Right };
        private static readonly float[] FnfLaneX = { -1.35f, -0.45f, 0.45f, 1.35f };
        private static readonly Color[] FnfLaneColors =
        {
            new(0.95f, 0.25f, 0.75f, 1f), new(0.15f, 0.85f, 0.95f, 1f),
            new(0.25f, 0.92f, 0.35f, 1f), new(1.00f, 0.42f, 0.18f, 1f)
        };
        private static readonly Color FnfReceptorBaseColor = new(0.55f, 0.55f, 0.62f, 0.65f);
        private static readonly string[] BlimLines =
        {
            "Да не туда! Смотри, куда я смотрю!",
            "Я же тебе показываю - это так сложно?!",
            "Смотри туда! Я вообще-то здесь!"
        };
        private static readonly string[] BlimHitLines =
        {
            "Во! Вот туда!",
            "Да, ты правда смотришь!",
            "Ого, успел! Давай ещё!"
        };

        // 3. Нано: сопровождение или догонялки со стрелкой-трекером
        private bool _nanoActive, _nanoRunningAway, _nanoHasEscaped, _nanoWaitHintShown;
        private float _nanoEscapeTimer, _nanoFleeSpeed = 5.3f, _nanoCatchDist = 2.6f, _nanoEscortSpeed = 5.4f, _nanoFollowDist = 6.0f;
        private Vector2 _nanoVel;
        private GameObject? _nanoArrowGo;
        private SpriteRenderer? _nanoArrowSr;

        // 4. Дап: холмы holms.png с пулом объектов - остаются на карте и опускаются по [E / Пробел]
        private struct DapHillPoolEntry { public GameObject Go; public SpriteRenderer Sr; public BoxCollider2D Col; }
        private struct DapHillInstance
        {
            public GameObject Go; public SpriteRenderer Sr; public BoxCollider2D Col;
            public Vector3 BasePos; public float TargetScale, Age, PopTimer; public bool PoppingOut;
        }
        private bool _dapActive, _dapScaleCached;
        private readonly List<DapHillInstance> _dapHills = new();
        private readonly Stack<DapHillPoolEntry> _dapHillPool = new();
        private float _dapHillSpawnTimer, _dapSpawnInterval = 0.48f, _dapClearRadius = 4.2f, _dapWalkSpeed = 3.2f;
        private int _dapHillsCleared, _dapHillSerial, _dapMaxHills = 8;
        private const float DapHillRiseDuration = 0.30f, DapHillPopOutDuration = 0.28f;
        private Vector3 _dapBaseScale = Vector3.one;
        private Vector2 _dapVel;
        private Camera? _mainCamera;

        private void Awake()
        {
            _mainCamera = Camera.main;
            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
#if UNITY_EDITOR
            if (hillSprite == null)
            {
                foreach (var obj in UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Sprites/holms.png"))
                    if (obj is Sprite s) { hillSprite = s; break; }
            }
#endif
        }

        private void Update()
        {
            if (storyController == null || storyController.IsPaused) return;
            try
            {
                if (_plobWallActive) UpdatePlobWall();
                if (_blimActive) UpdateBlimGaze();
                if (_nanoActive) UpdateNanoEscort();
                if (_dapActive) UpdateDapHills();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[ChubikChallenge2D] Ошибка обновления испытания: {ex.Message}");
            }
        }

        private void LateUpdate()
        {
            // Привязываем ритм-доску Блима к камере уже после SmoothDamp, чтобы она не отставала на кадр
            if (_blimActive && _blimBoardGo != null) _blimBoardGo.transform.position = GetFnfBoardWorldPosition();
        }

        public bool IsPlobWallActive => _plobWallActive;
        public bool IsBlimChallengeActive => _blimActive;
        public bool IsNanoChallengeActive => _nanoActive;
        public bool IsDapChallengeActive => _dapActive;
        public bool IsAnySpatialChallengeActive => _plobWallActive || _blimActive || _nanoActive || _dapActive;
        public int LastHillClearedFrame { get; private set; } = -1;

        public bool IsChallengeActiveFor(string chubikId) => chubikId.ToLowerInvariant() switch
        {
            "plob" => _plobWallActive,
            "blim" => _blimActive,
            "nano" => _nanoActive,
            "dap" => _dapActive,
            _ => false
        };

        private DifficultyLevel CurrentDifficulty =>
            storyController != null && storyController.Engine is not null
                ? storyController.Engine.Difficulty.Level
                : DifficultyLevel.Medium;

        public bool HasDapHillInClearRange()
        {
            if (!_dapActive || playerTransform == null) return false;
            for (int i = 0; i < _dapHills.Count; i++)
            {
                if (_dapHills[i].PoppingOut || _dapHills[i].Go == null) continue;
                if (Vector2.Distance(playerTransform.position, _dapHills[i].BasePos) <= _dapClearRadius) return true;
            }
            return false;
        }

        /// <summary>Отменяет только испытание указанного Чубика, не затрагивая активный квест другого героя.</summary>
        public void CancelChallengeFor(string chubikId)
        {
            switch (chubikId.ToLowerInvariant())
            {
                case "plob":
                    ClearPlobWall();
                    break;
                case "blim":
                    ClearFnfNotes();
                    _blimActive = false; _blimStep = _blimMistakes = 0; _lastFnfLane = -1; _sameLaneStreak = 0;
                    if (_blimBoardGo != null) _blimBoardGo.SetActive(false);
                    if (blimNpc != null)
                    {
                        if (_blimScaleCached) blimNpc.transform.localScale = _blimBaseScale;
                        blimNpc.SetSolidColliderEnabled(true);
                    }
                    if (storyController != null) storyController.SetChallengeMovementLock(false);
                    break;
                case "nano":
                    _nanoActive = _nanoRunningAway = _nanoHasEscaped = _nanoWaitHintShown = false;
                    _nanoEscapeTimer = 0f; _nanoVel = Vector2.zero;
                    if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
                    if (nanoNpc != null) nanoNpc.SetSolidColliderEnabled(true);
                    break;
                case "dap":
                    ClearAllDapHills();
                    _dapActive = false; _dapHillSpawnTimer = 0f; _dapHillsCleared = 0; _dapVel = Vector2.zero;
                    if (dapNpc != null)
                    {
                        if (_dapScaleCached) dapNpc.transform.localScale = _dapBaseScale;
                        dapNpc.SetSolidColliderEnabled(true);
                    }
                    break;
            }

            if (storyController != null && !IsAnySpatialChallengeActive)
                storyController.SetChallengeFocusHud(false);
        }

        /// <summary>Полностью сбрасывает все 4 испытания, очищает/возвращает в пулы объекты и возвращает управление.</summary>
        public void ResetAllChallenges()
        {
            ClearPlobWall();
            ClearAllDapHills();
            ClearFnfNotes();

            LastHillClearedFrame = -1;
            _blimActive = false; _blimStep = _blimMistakes = 0; _lastFnfLane = -1; _sameLaneStreak = 0;
            if (_blimBoardGo != null) _blimBoardGo.SetActive(false);
            if (blimNpc != null)
            {
                if (_blimScaleCached) blimNpc.transform.localScale = _blimBaseScale;
                blimNpc.SetSolidColliderEnabled(true);
            }

            _nanoActive = _nanoRunningAway = _nanoHasEscaped = _nanoWaitHintShown = false;
            _nanoEscapeTimer = 0f; _nanoVel = Vector2.zero;
            if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
            if (nanoNpc != null) nanoNpc.SetSolidColliderEnabled(true);

            _dapActive = false; _dapHillSpawnTimer = 0f; _dapHillsCleared = 0; _dapVel = Vector2.zero;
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

        // --- 1. ПЛОБ: стена из синих монолитов ---

        public void SpawnPlobWall()
        {
            ClearPlobWall();
            if (plobNpc == null) return;

            Vector3 basePos = plobNpc.transform.position;
            float dirX = basePos.x > 6f ? -1f : 1f;
            if (playerTransform != null)
                playerTransform.position = ClampToArena(basePos + new Vector3(dirX * 7.5f, 0f, 0f), 20f, playerTransform.position.z);

            (_plobSpawnInterval, _plobMaxMonoliths) = CurrentDifficulty switch
            {
                DifficultyLevel.Easy => (3.4f, 4),
                DifficultyLevel.Hard => (1.05f, 14),
                _ => (2.5f, 6)
            };

            Vector3[] offsets = CurrentDifficulty == DifficultyLevel.Hard
                ? new Vector3[] { new(dirX * 3.4f, 1.3f, 0f), new(dirX * 3.4f, -1.3f, 0f), new(dirX * 4.9f, 0f, 0f), new(dirX * 2.5f, 0f, 0f) }
                : new Vector3[] { new(dirX * 3.4f, 1.3f, 0f), new(dirX * 3.4f, -1.3f, 0f) };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 candidate = ClampToArena(basePos + offsets[i], 20f, basePos.z);
                if (IsValidMonolithPos(candidate, basePos)) CreatePlobMonolith(candidate);
            }

            _plobWallActive = true;
            _plobWallSpawnTimer = 1.3f;
            if (storyController != null)
            {
                storyController.SetChallengeFocusHud(true, false);
                storyController.ShowQuestStatus("Плоб обиделся и ставит монолиты из своих копий на твоём пути! Обойди их, подойди к Плобу и нажми [E].");
            }
        }

        public void ClearPlobWall()
        {
            _plobWallActive = false;
            for (int i = 0; i < _plobWallObjects.Count; i++)
                if (_plobWallObjects[i] != null) Destroy(_plobWallObjects[i]);
            _plobWallObjects.Clear();

            if (!_blimActive && !_nanoActive && !_dapActive && storyController != null)
                storyController.SetChallengeFocusHud(false);
        }

        private void UpdatePlobWall()
        {
            if (storyController == null || storyController.IsDialogueOpen || plobNpc == null || playerTransform == null) return;
            Vector3 playerPos = playerTransform.position, plobPos = plobNpc.transform.position;
            if (Vector2.Distance(playerPos, plobPos) <= 2.6f) return;

            _plobWallSpawnTimer -= Time.deltaTime;
            if (_plobWallSpawnTimer > 0f) return;
            _plobWallSpawnTimer = _plobSpawnInterval;

            Vector2 toPlob = (Vector2)(plobPos - playerPos);
            toPlob = toPlob.sqrMagnitude < 0.001f ? Vector2.left : toPlob.normalized;
            Vector2 perp = new(-toPlob.y, toPlob.x);

            for (int attempt = 0; attempt < 6; attempt++)
            {
                Vector3 candidate = ClampToArena(playerPos + (Vector3)(toPlob * Random.Range(2.4f, 3.8f) + perp * Random.Range(-2.2f, 2.2f)), 20f, plobPos.z);
                if (!IsValidMonolithPos(candidate, plobPos)) continue;
                CreatePlobMonolith(candidate);
                break;
            }
        }

        private bool IsValidMonolithPos(Vector3 candidate, Vector3 plobPos) =>
            Vector2.Distance(candidate, plobPos) >= 2.2f &&
            (playerTransform == null || Vector2.Distance(candidate, playerTransform.position) >= 1.9f);

        private void CreatePlobMonolith(Vector3 pos)
        {
            while (_plobWallObjects.Count >= _plobMaxMonoliths)
            {
                GameObject oldest = _plobWallObjects[0];
                _plobWallObjects.RemoveAt(0);
                if (oldest != null) Destroy(oldest);
            }

            var go = new GameObject($"PlobMonolith_{_plobMonolithSerial++}", typeof(SpriteRenderer), typeof(BoxCollider2D));
            go.transform.position = pos;
            go.transform.localScale = new Vector3(0.16f, 0.22f, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = plobCopySprite;
            sr.color = new Color(0.50f, 0.72f, 1f, 0.96f);
            sr.sortingOrder = 4;
            go.GetComponent<BoxCollider2D>().isTrigger = false;

            _plobWallObjects.Add(go);
            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayRhythmMiss();
        }

        // --- 2. БЛИМ: ритм-игра Friday Night Funkin' ---

        public void StartBlimGazeChallenge()
        {
            if (blimNpc == null) return;
            if (!_blimScaleCached) { _blimBaseScale = blimNpc.transform.localScale; _blimScaleCached = true; }

            ClearFnfNotes();
            _blimActive = true; _blimStep = _blimMistakes = 0; _lastFnfLane = -1; _sameLaneStreak = 0; _fnfSpawnTimer = 0.25f;

            (_blimTotalSteps, _fnfScrollSpeed, _fnfSpawnInterval, _fnfIntervalJitter, _fnfBurstChance, _blimMissPenalty) = CurrentDifficulty switch
            {
                DifficultyLevel.Easy => (Random.Range(4, 7), Random.Range(1.75f, 2.25f), Random.Range(1.00f, 1.30f), 0.12f, 0f, -6),
                DifficultyLevel.Hard => (Random.Range(10, 15), Random.Range(4.2f, 5.0f), Random.Range(0.40f, 0.56f), 0.16f, 0.45f, -11),
                _ => (Random.Range(6, 9), Random.Range(2.35f, 2.85f), Random.Range(0.78f, 1.05f), 0.18f, 0.20f, -8)
            };

            EnsureBlimBoard();
            if (_blimBoardGo != null)
            {
                _blimBoardGo.SetActive(true);
                _blimBoardGo.transform.position = GetFnfBoardWorldPosition();
            }

            if (storyController != null)
            {
                storyController.SetChallengeFocusHud(true, true);
                storyController.SetChallengeMovementLock(true);
                storyController.ShowQuestStatus($"Блим (ритм): нажимай WASD / стрелки, когда нота дойдёт до верхнего ряда! (0/{_blimTotalSteps})");
            }
        }

        private void EnsureBlimBoard()
        {
            if (_blimBoardGo != null) return;
            _blimBoardGo = new GameObject("BlimFnfBoard");
            for (int i = 0; i < 4; i++)
            {
                var rec = new GameObject($"Receptor_{FnfLaneOrder[i]}", typeof(SpriteRenderer));
                rec.transform.SetParent(_blimBoardGo.transform, false);
                rec.transform.localPosition = new Vector3(FnfLaneX[i], FnfReceptorY, 0f);
                rec.transform.localScale = new Vector3(0.11f, 0.11f, 1f);
                var sr = rec.GetComponent<SpriteRenderer>();
                sr.sprite = GetSpriteForDir(FnfLaneOrder[i]);
                sr.color = FnfReceptorBaseColor;
                sr.sortingOrder = 10;
                _blimReceptors[i] = sr;
            }
        }

        private void SpawnRandomFnfNote()
        {
            if (_blimBoardGo == null) return;
            int lane = Random.Range(0, 4);
            // Не допускаем 3 одинаковые стрелки подряд — ритм остаётся живым
            if (lane == _lastFnfLane && _sameLaneStreak >= 2) lane = (lane + Random.Range(1, 4)) % 4;
            _sameLaneStreak = lane == _lastFnfLane ? _sameLaneStreak + 1 : 1;
            _lastFnfLane = lane;
            GazeDir dir = FnfLaneOrder[lane];

            GameObject? noteGo = null;
            while (_fnfNotePool.Count > 0 && noteGo == null) noteGo = _fnfNotePool.Pop();

            if (noteGo == null)
            {
                noteGo = new GameObject($"FnfNote_{dir}", typeof(SpriteRenderer));
                noteGo.transform.SetParent(_blimBoardGo.transform, false);
            }
            else
            {
                noteGo.name = $"FnfNote_{dir}";
                noteGo.SetActive(true);
            }

            noteGo.transform.localPosition = new Vector3(FnfLaneX[lane], FnfSpawnY, 0f);
            noteGo.transform.localScale = new Vector3(0.105f, 0.105f, 1f);
            var sr = noteGo.GetComponent<SpriteRenderer>();
            if (sr != null) { sr.sprite = GetSpriteForDir(dir); sr.color = FnfLaneColors[lane]; sr.sortingOrder = 11; }
            _fnfNotes.Add(new FnfNote { Go = noteGo, Dir = dir, LocalY = FnfSpawnY });
        }

        private void ReturnFnfNoteToPool(GameObject? noteGo)
        {
            if (noteGo == null) return;
            noteGo.SetActive(false);
            _fnfNotePool.Push(noteGo);
        }

        private void ClearFnfNotes()
        {
            for (int i = 0; i < _fnfNotes.Count; i++) ReturnFnfNoteToPool(_fnfNotes[i].Go);
            _fnfNotes.Clear();
        }

        private void UpdateBlimGaze()
        {
            if (blimNpc == null || storyController == null) return;

            // Вспышка и пульс верхних дорожек при попадании/промахе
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

            if (storyController.IsDialogueOpen || storyController.IsTutorialOpen) return;

            if (_blimScaleCached)
            {
                float beat = Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI / Mathf.Max(0.4f, _fnfSpawnInterval)));
                blimNpc.transform.localScale = new Vector3(_blimBaseScale.x * (1f - beat * 0.05f), _blimBaseScale.y * (1f + beat * 0.07f), _blimBaseScale.z);
            }

            _fnfSpawnTimer -= Time.deltaTime;
            if (_fnfSpawnTimer <= 0f)
            {
                float nextDelay = _fnfSpawnInterval + Random.Range(-_fnfIntervalJitter, _fnfIntervalJitter);
                if (_fnfBurstChance > 0f && Random.value < _fnfBurstChance) nextDelay *= 0.65f;
                float minSpawnDelay = CurrentDifficulty == DifficultyLevel.Hard ? 0.26f : 0.42f;
                _fnfSpawnTimer = Mathf.Max(minSpawnDelay, nextDelay);
                SpawnRandomFnfNote();
            }

            int patience = storyController.Engine?.Difficulty.PatienceLimit ?? 4;

            for (int i = _fnfNotes.Count - 1; i >= 0; i--)
            {
                FnfNote note = _fnfNotes[i];
                if (note.Go == null) { _fnfNotes.RemoveAt(i); continue; }

                note.LocalY += _fnfScrollSpeed * Time.deltaTime;
                note.Go.transform.localPosition = new Vector3(note.Go.transform.localPosition.x, note.LocalY, 0f);
                _fnfNotes[i] = note;

                if (note.LocalY > FnfReceptorY + 0.82f)
                {
                    int missLane = GetLaneIndex(note.Dir);
                    ReturnFnfNoteToPool(note.Go);
                    _fnfNotes.RemoveAt(i);
                    TriggerReceptorFlash(missLane, new Color(0.95f, 0.20f, 0.28f, 1f));
                    RegisterBlimMistake(patience, "Пропуск!");
                    if (!_blimActive) return;
                }
            }

            GazeDir? pressed = ReadDirectionKeyDown();
            if (!pressed.HasValue) return;

            int laneIdx = GetLaneIndex(pressed.Value);
            int bestIdx = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _fnfNotes.Count; i++)
            {
                if (_fnfNotes[i].Dir != pressed.Value) continue;
                float d = Mathf.Abs(_fnfNotes[i].LocalY - FnfReceptorY);
                if (d < bestDist) { bestDist = d; bestIdx = i; }
            }

            float hitWindow = CurrentDifficulty == DifficultyLevel.Hard ? 0.62f : 0.78f;
            if (bestIdx >= 0 && bestDist <= hitWindow)
            {
                ReturnFnfNoteToPool(_fnfNotes[bestIdx].Go);
                _fnfNotes.RemoveAt(bestIdx);
                TriggerReceptorFlash(laneIdx, FnfLaneColors[laneIdx]);
                if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayRhythmHit(laneIdx);

                if (++_blimStep >= _blimTotalSteps)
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
                    storyController.ShowQuestStatus($"{(bestDist <= 0.28f ? "Идеально!" : "Хорошо!")} Блим: «{BlimHitLines[_blimStep % BlimHitLines.Length]}» ({_blimStep}/{_blimTotalSteps})");
                }
            }
            else
            {
                TriggerReceptorFlash(laneIdx, new Color(0.95f, 0.20f, 0.28f, 1f));
                RegisterBlimMistake(patience, "Мимо!");
            }
        }

        private void RegisterBlimMistake(int patienceLimit, string prefix)
        {
            if (blimNpc == null || storyController == null) return;
            _blimMistakes++;
            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayRhythmMiss();
            storyController.ApplyChallengeMoodPenalty(_blimMissPenalty, blimNpc.ChubikId);
            if (!_blimActive) return;

            if (_blimMistakes >= patienceLimit)
            {
                _blimStep = _blimMistakes = 0;
                ClearFnfNotes();
                _fnfSpawnTimer = 0.6f;
                storyController.ShowQuestStatus($"Блим надулся! Сбился с ритма — пробуй снова (0/{_blimTotalSteps}).");
            }
            else
            {
                storyController.ShowQuestStatus($"{prefix} Блим: «{BlimLines[_blimMistakes % BlimLines.Length]}» ({_blimMistakes}/{patienceLimit}).");
            }
        }

        private void TriggerReceptorFlash(int lane, Color color)
        {
            if (lane >= 0 && lane < 4) { _receptorFlashTimers[lane] = 0.22f; _receptorFlashColors[lane] = color; }
        }

        private static int GetLaneIndex(GazeDir dir)
        {
            for (int i = 0; i < FnfLaneOrder.Length; i++) if (FnfLaneOrder[i] == dir) return i;
            return 0;
        }

        private static GazeDir? ReadDirectionKeyDown()
        {
            if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)) return GazeDir.Left;
            if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) return GazeDir.Right;
            if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) return GazeDir.Up;
            if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)) return GazeDir.Down;
            return null;
        }

        // --- 3. НАНО: сопровождение или простая погоня ---

        public void StartNanoEscortChallenge(bool startWithRunAway)
        {
            if (nanoNpc == null) return;
            (_nanoFleeSpeed, _nanoCatchDist, _nanoEscortSpeed, _nanoFollowDist) = CurrentDifficulty switch
            {
                DifficultyLevel.Easy => (4.3f, 3.0f, 5.0f, 7.5f),
                DifficultyLevel.Hard => (7.7f, 1.95f, 7.5f, 4.2f),
                _ => (5.3f, 2.6f, 5.4f, 6.0f)
            };
            _nanoActive = true; _nanoRunningAway = startWithRunAway;
            _nanoHasEscaped = _nanoWaitHintShown = false;
            _nanoEscapeTimer = 0f; _nanoVel = Vector2.zero;
            nanoNpc.SetSolidColliderEnabled(false);

            if (_nanoArrowGo == null)
            {
                _nanoArrowGo = new GameObject("NanoTrackerArrow", typeof(SpriteRenderer));
                _nanoArrowGo.transform.localScale = new Vector3(0.12f, 0.12f, 1f);
                _nanoArrowSr = _nanoArrowGo.GetComponent<SpriteRenderer>();
                _nanoArrowSr.sortingOrder = 10;
                _nanoArrowSr.color = new Color(0.98f, 0.85f, 0.15f, 1f);
            }
            if (!_nanoRunningAway && _nanoArrowGo != null) _nanoArrowGo.SetActive(false);

            if (storyController != null)
            {
                storyController.SetChallengeFocusHud(true, false);
                storyController.ShowQuestStatus(startWithRunAway
                    ? "Нано: «Эй, ты чего там ползёшь? Догоняй!» - беги по стрелке!"
                    : "Иди рядом с Нано до точки сбора у регистрации!");
            }
        }

        private void UpdateNanoEscort()
        {
            if (nanoNpc == null || playerTransform == null || storyController == null) return;
            Transform? regSpot = nanoNpc.RegistrationSpot;
            if (regSpot == null) { _nanoActive = _nanoRunningAway = false; nanoNpc.CompleteQuest(); return; }

            Vector3 nanoPos = nanoNpc.transform.position, playerPos = playerTransform.position, spotPos = regSpot.position;
            float distToPlayer = Vector2.Distance(nanoPos, playerPos);
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            if (_nanoRunningAway)
            {
                if (_nanoArrowGo != null && _nanoArrowSr != null)
                {
                    _nanoArrowGo.SetActive(true);
                    _nanoArrowGo.transform.position = playerPos + new Vector3(0f, 1.8f, 0f);
                    _nanoArrowSr.sprite = GetSpriteForVector((nanoPos - playerPos).normalized);
                }

                Vector2 fleeDir = (Vector2)(nanoPos - playerPos);
                fleeDir = fleeDir.sqrMagnitude < 0.001f ? Vector2.right : fleeDir.normalized;
                if (Mathf.Abs(nanoPos.x) > 17f || Mathf.Abs(nanoPos.y) > 17f)
                    fleeDir = (fleeDir * 0.45f + (-((Vector2)nanoPos)).normalized * 0.55f).normalized;

                _nanoVel = Vector2.Lerp(_nanoVel, fleeDir * _nanoFleeSpeed, 1f - Mathf.Exp(-11f * dt));
                Vector3 nextPos = ClampToArena(nanoPos + (Vector3)(_nanoVel * dt), 19.5f, nanoPos.z);
                nanoNpc.transform.position = nextPos;

                _nanoEscapeTimer += dt;
                if (_nanoEscapeTimer >= 0.8f || distToPlayer >= 4.5f) _nanoHasEscaped = true;
                if (_nanoHasEscaped && Vector2.Distance(nextPos, playerPos) <= _nanoCatchDist)
                {
                    _nanoRunningAway = _nanoHasEscaped = _nanoWaitHintShown = false;
                    if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
                    if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayPickup();
                    storyController.ShowQuestStatus("Ты догнал Нано! Теперь иди рядом с ним к регистрации.");
                }
                return;
            }

            if (_nanoArrowGo != null) _nanoArrowGo.SetActive(false);
            if (Vector2.Distance(nanoPos, spotPos) <= 1.2f)
            {
                _nanoActive = false;
                nanoNpc.SetSolidColliderEnabled(true);
                storyController.SetChallengeFocusHud(false);
                nanoNpc.CompleteQuest();
                return;
            }

            Vector2 targetVel = Vector2.zero;
            if (distToPlayer <= _nanoFollowDist)
            {
                _nanoWaitHintShown = false;
                Vector2 toSpot = (Vector2)(spotPos - nanoPos);
                if (toSpot.sqrMagnitude > 0.001f) targetVel = toSpot.normalized * _nanoEscortSpeed;
            }
            else if (!_nanoWaitHintShown)
            {
                _nanoWaitHintShown = true;
                storyController.ShowQuestStatus("Нано: «Ладно-ладно, держись рядом, а то без меня заблудишься!»");
            }

            _nanoVel = Vector2.Lerp(_nanoVel, targetVel, 1f - Mathf.Exp(-11f * dt));
            if (_nanoVel.sqrMagnitude > 0.0004f) nanoNpc.transform.position = nanoPos + (Vector3)(_nanoVel * dt);
        }

        // --- 4. ДАП: динамические холмы holms.png ---

        public void StartDapHillsChallenge()
        {
            if (dapNpc == null) return;
            ClearAllDapHills();
            if (dapNpc.RegistrationSpot == null) { dapNpc.CompleteQuest(); return; }

            (_dapSpawnInterval, _dapMaxHills, _dapClearRadius, _dapWalkSpeed) = CurrentDifficulty switch
            {
                DifficultyLevel.Easy => (0.85f, 5, 4.8f, 3.6f),
                DifficultyLevel.Hard => (0.14f, 18, 3.2f, 2.6f),
                _ => (0.48f, 8, 4.2f, 3.2f)
            };
            _dapActive = true; _dapHillSpawnTimer = 0.10f; _dapHillsCleared = 0; _dapVel = Vector2.zero;
            if (!_dapScaleCached) { _dapBaseScale = dapNpc.transform.localScale; _dapScaleCached = true; }
            dapNpc.SetSolidColliderEnabled(false);

            if (storyController != null)
            {
                storyController.SetChallengeFocusHud(true, false);
                storyController.ShowQuestStatus("Холмы остаются на карте - обходи их или нажимай [E], чтобы опустить, и веди Дапа к друзьям!");
            }
        }

        private void ClearAllDapHills()
        {
            for (int i = 0; i < _dapHills.Count; i++) ReturnDapHillToPool(_dapHills[i]);
            _dapHills.Clear();
        }

        private void ReturnDapHillToPool(in DapHillInstance hill)
        {
            if (hill.Go == null) return;
            if (hill.Col != null) hill.Col.enabled = false;
            hill.Go.SetActive(false);
            _dapHillPool.Push(new DapHillPoolEntry { Go = hill.Go, Sr = hill.Sr, Col = hill.Col });
        }

        private void SpawnRandomVisibleHill()
        {
            if (_dapHills.Count >= _dapMaxHills || playerTransform == null || dapNpc == null) return;
            Camera? cam = GetMainCamera();
            Vector3 center = cam != null && cam.orthographic ? cam.transform.position : playerTransform.position;
            float halfH = cam != null && cam.orthographic ? cam.orthographicSize : 4.2f;
            float halfW = cam != null && cam.orthographic ? halfH * cam.aspect : 7.5f;

            float minX = Mathf.Max(-20f, center.x - halfW + 1.3f), maxX = Mathf.Min(20f, center.x + halfW - 1.3f);
            float minY = Mathf.Max(-20f, center.y - halfH + 1.3f), maxY = Mathf.Min(20f, center.y + halfH - 1.3f);
            if (minX >= maxX || minY >= maxY) return;

            Vector3 chosen = Vector3.zero;
            bool found = false;
            float playerClear = CurrentDifficulty == DifficultyLevel.Hard ? 1.75f : 2.2f;
            float hillSpacing = CurrentDifficulty == DifficultyLevel.Hard ? 1.45f : 1.9f;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                Vector3 c = new(Random.Range(minX, maxX), Random.Range(minY, maxY), 0f);
                if (Vector2.Distance(c, playerTransform.position) < playerClear || Vector2.Distance(c, dapNpc.transform.position) < 1.8f) continue;
                bool overlaps = false;
                for (int j = 0; j < _dapHills.Count; j++)
                    if (_dapHills[j].Go != null && Vector2.Distance(c, _dapHills[j].BasePos) < hillSpacing) { overlaps = true; break; }
                if (!overlaps) { chosen = c; found = true; break; }
            }
            if (!found) return;

            DapHillPoolEntry entry = default;
            while (_dapHillPool.Count > 0 && entry.Go == null) entry = _dapHillPool.Pop();

            GameObject go; SpriteRenderer sr; BoxCollider2D col;
            if (entry.Go == null)
            {
                go = new GameObject($"DapHill_{_dapHillSerial++}", typeof(SpriteRenderer), typeof(BoxCollider2D));
                sr = go.GetComponent<SpriteRenderer>();
                col = go.GetComponent<BoxCollider2D>();
            }
            else { go = entry.Go; sr = entry.Sr; col = entry.Col; go.SetActive(true); }

            float tint = Random.Range(0.90f, 1.04f);
            sr.sprite = hillSprite != null ? hillSprite : arrowUpSprite;
            sr.color = new Color(Mathf.Clamp01(tint), Mathf.Clamp01(tint * 1.02f), Mathf.Clamp01(tint * 0.96f), 0.25f);
            sr.sortingOrder = 5;
            col.isTrigger = false;

            var inst = new DapHillInstance
            {
                Go = go, Sr = sr, Col = col, BasePos = chosen,
                TargetScale = Random.Range(0.13f, 0.19f)
            };
            ApplyHillVisual(inst, 1.15f, 0.01f / inst.TargetScale, -0.55f, 0.25f, false);
            _dapHills.Add(inst);
        }

        private void UpdateDapHills()
        {
            if (dapNpc == null || playerTransform == null || storyController == null) return;
            Transform? regSpot = dapNpc.RegistrationSpot;
            if (regSpot == null)
            {
                _dapActive = false; ClearAllDapHills(); storyController.SetChallengeFocusHud(false); dapNpc.CompleteQuest();
                return;
            }

            if (!storyController.IsDialogueOpen)
            {
                _dapHillSpawnTimer -= Time.deltaTime;
                if (_dapHillSpawnTimer <= 0f) { _dapHillSpawnTimer = _dapSpawnInterval; SpawnRandomVisibleHill(); }
            }

            Camera? cam = GetMainCamera();
            Vector3 camCenter = cam != null && cam.orthographic ? cam.transform.position : playerTransform.position;
            float halfH = cam != null && cam.orthographic ? cam.orthographicSize : 4.2f;
            float halfW = cam != null && cam.orthographic ? halfH * cam.aspect : 7.5f;

            // Анимация появления, удержания в зоне видимости, удаления за кадром и опускания по [E / Пробел]
            for (int i = _dapHills.Count - 1; i >= 0; i--)
            {
                DapHillInstance h = _dapHills[i];
                if (h.Go == null) { _dapHills.RemoveAt(i); continue; }

                // Убираем холм, если он ушёл за границу экрана игрока - так они появляются всю дорогу
                if (Mathf.Abs(h.BasePos.x - camCenter.x) > halfW + 1.8f || Mathf.Abs(h.BasePos.y - camCenter.y) > halfH + 1.8f)
                {
                    ReturnDapHillToPool(h);
                    _dapHills.RemoveAt(i);
                    continue;
                }

                if (h.PoppingOut)
                {
                    h.PopTimer += Time.deltaTime;
                    if (h.PopTimer >= DapHillPopOutDuration) { ReturnDapHillToPool(h); _dapHills.RemoveAt(i); continue; }
                    float t = Mathf.Clamp01(h.PopTimer / DapHillPopOutDuration), inv = 1f - t;
                    ApplyHillVisual(h, 1f + 0.08f * t, inv, -0.55f * t, inv, false);
                    _dapHills[i] = h;
                    continue;
                }

                float riseDuration = CurrentDifficulty == DifficultyLevel.Hard ? 0.16f : DapHillRiseDuration;
                if (h.Age < riseDuration)
                {
                    h.Age += Time.deltaTime;
                    float t = Mathf.Clamp01(h.Age / riseDuration), ease = 1f - (1f - t) * (1f - t);
                    ApplyHillVisual(h, Mathf.Lerp(1.15f, 1f, ease), ease, Mathf.Lerp(-0.55f, 0f, ease), Mathf.Lerp(0.25f, 1f, ease), t >= 0.35f);
                }
                else
                {
                    ApplyHillVisual(h, 1f, 1f, 0f, 1f, true);
                }
                _dapHills[i] = h;
            }

            // Опускаем ближайший холм обратно под землю по [E / Пробел]
            if (!storyController.IsDialogueOpen && !storyController.IsTutorialOpen && !storyController.WasDialogueClosedThisFrame && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space)))
            {
                int nearest = -1; float best = _dapClearRadius;
                for (int i = 0; i < _dapHills.Count; i++)
                {
                    if (_dapHills[i].PoppingOut || _dapHills[i].Go == null) continue;
                    float d = Vector2.Distance(playerTransform.position, _dapHills[i].BasePos);
                    if (d <= best) { best = d; nearest = i; }
                }
                if (nearest >= 0)
                {
                    DapHillInstance hit = _dapHills[nearest];
                    hit.PoppingOut = true; hit.PopTimer = 0f;
                    if (hit.Col != null) hit.Col.enabled = false;
                    _dapHills[nearest] = hit;
                    _dapHillsCleared++;
                    LastHillClearedFrame = Time.frameCount;
                    if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayPickup();
                    storyController.ShowQuestStatus($"Холм опущен ({_dapHillsCleared})! Веди Дапа к друзьям!");
                }
            }

            Vector3 dapPos = dapNpc.transform.position, spotPos = regSpot.position;
            if (Vector2.Distance(dapPos, spotPos) <= 1.2f)
            {
                _dapActive = false; ClearAllDapHills();
                if (_dapScaleCached) dapNpc.transform.localScale = _dapBaseScale;
                dapNpc.SetSolidColliderEnabled(true);
                storyController.SetChallengeFocusHud(false);
                dapNpc.CompleteQuest();
                return;
            }

            Vector2 dirToSpot = ((Vector2)(spotPos - dapPos)).normalized;
            bool blocked = false;
            for (int i = 0; i < _dapHills.Count; i++)
            {
                var h = _dapHills[i];
                if (h.PoppingOut || h.Go == null || h.Col == null || !h.Col.enabled) continue;
                Vector2 toHill = (Vector2)(h.BasePos - dapPos);
                if (toHill.magnitude < 1.85f && Vector2.Dot(toHill.normalized, dirToSpot) > 0.35f) { blocked = true; break; }
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector2 targetVel = Vector2.Distance(dapPos, playerTransform.position) <= 7.0f && !blocked ? dirToSpot * _dapWalkSpeed : Vector2.zero;
            _dapVel = Vector2.Lerp(_dapVel, targetVel, 1f - Mathf.Exp(-7f * dt));
            if (_dapVel.sqrMagnitude > 0.0004f) dapNpc.transform.position = dapPos + (Vector3)(_dapVel * dt);

            if (_dapScaleCached)
            {
                float wave = Mathf.Sin(Time.time * 10f);
                dapNpc.transform.localScale = new Vector3(_dapBaseScale.x * (1f - wave * 0.08f), _dapBaseScale.y * (1f + wave * 0.10f), _dapBaseScale.z);
            }
        }

        private static void ApplyHillVisual(in DapHillInstance h, float sx, float sy, float offsetY, float alpha, bool colEnabled)
        {
            h.Go.transform.position = h.BasePos + new Vector3(0f, offsetY, 0f);
            h.Go.transform.localScale = new Vector3(h.TargetScale * sx, Mathf.Max(0.01f, h.TargetScale * sy), 1f);
            if (h.Sr != null) { Color c = h.Sr.color; c.a = alpha; h.Sr.color = c; }
            if (h.Col != null) h.Col.enabled = colEnabled;
        }

        // --- Общие хелперы ---

        private Camera? GetMainCamera() => _mainCamera != null ? _mainCamera : (_mainCamera = Camera.main);

        private Vector3 GetFnfBoardWorldPosition()
        {
            Camera? cam = GetMainCamera();
            if (cam != null) return new Vector3(cam.transform.position.x, cam.transform.position.y + 0.35f, 0f);
            if (playerTransform != null) return new Vector3(playerTransform.position.x, playerTransform.position.y + 0.35f, 0f);
            return blimNpc != null ? blimNpc.transform.position + new Vector3(0f, 1.4f, 0f) : Vector3.zero;
        }

        private static Vector3 ClampToArena(Vector3 pos, float limit, float z) =>
            new(Mathf.Clamp(pos.x, -limit, limit), Mathf.Clamp(pos.y, -limit, limit), z);

        private Sprite? GetSpriteForDir(GazeDir dir) => dir switch
        {
            GazeDir.Left => arrowLeftSprite,
            GazeDir.Right => arrowRightSprite,
            GazeDir.Up => arrowUpSprite,
            _ => arrowDownSprite
        };

        private Sprite? GetSpriteForVector(Vector2 dir) =>
            Mathf.Abs(dir.x) >= Mathf.Abs(dir.y)
                ? (dir.x < 0f ? arrowLeftSprite : arrowRightSprite)
                : (dir.y >= 0f ? arrowUpSprite : arrowDownSprite);
    }
}
#endif
