using System;
using Chubiki.Exceptions;
using Chubiki.Models;

namespace Chubiki.Systems
{
    /// <summary>
    /// Runs the 4 plot-specific character challenges using pure C# logic.
    /// In Unity 2D, these can also be swapped/extended with spatial 2D triggers in ChubikNPC2D.
    /// </summary>
    public class ChallengeManager
    {
        public ChallengeOutcome Execute(
            string challengeId,
            CharacterRole character,
            DifficultySettings difficulty,
            IChallengePrompt prompt) =>
            challengeId switch
            {
                "PlobWall" => RunPlobWall(character, difficulty, prompt),
                "PlobCancelWall" => new ChallengeOutcome(true, 0, "Ты пообещал Плобу принести бабочку."),
                "PlobFollow" => new ChallengeOutcome(true, 0, "Плоб тихо идёт следом за тобой. Вместе вы находите бабочку на цветке!"),
                "PlobLeave" or "ChubikLeave" => new ChallengeOutcome(false, 0, $"{character.Name} обиделся и тихо ушёл..."),
                "BlimGaze" => RunBlimGaze(character, difficulty, prompt),
                "NanoEscort" or "NanoRunAway" => RunNanoEscort(character, difficulty, prompt),
                "DapHills" => RunDapHills(character, difficulty, prompt),
                _ => throw new ChubikiGameException($"Неизвестное испытание: «{challengeId}».")
            };

        private ChallengeOutcome RunPlobWall(
            CharacterRole plob,
            DifficultySettings difficulty,
            IChallengePrompt prompt)
        {
            prompt.ShowChallengeBanner(
                "Испытание Плоба: Живая стена",
                "Плоб упрямо копирует себя, перегораживая белое пространство! Проскользни мимо его синих копий.");

            var waves = new (string Cue, int SafeOption, string Hint)[]
            {
                ("Синие копии Плоба сдвигаются слева и по центру!", 2, "Свободный проход — справа."),
                ("Копии выстроились справа и в центре, перекрывая путь!", 0, "Проскользни вдоль левого края."),
                ("Плоб выставил копии по краям, оставив узкий просвет впереди!", 1, "Иди прямо по центру.")
            };

            string[] directions = { "Проскользнуть слева", "Пройти по центру", "Обойти справа" };
            int mistakes = 0;

            foreach (var (cue, safeOption, hint) in waves)
            {
                prompt.ShowChallengeMessage(cue, difficulty.AlwaysShowHints ? hint : null);
                int choice = prompt.AskChallengeOption("Куда двигаться?", directions);

                if (choice == safeOption)
                {
                    prompt.ShowChallengeMessage("Отлично! Ты ловко обошёл синие копии Плоба.");
                }
                else
                {
                    mistakes++;
                    prompt.ShowChallengeMessage("Бум! Ты врезался в упрямую копию Плоба и откатился назад.");
                    if (mistakes >= difficulty.PatienceLimit)
                    {
                        return new ChallengeOutcome(false, -15, "Стена из копий Плоба оказалась слишком плотной!");
                    }
                }
            }

            ChallengeOutcome baseOutcome = plob.RunChallenge(difficulty);
            return new ChallengeOutcome(
                true,
                Math.Max(-5, baseOutcome.MoodDelta - mistakes * 5),
                $"Ты прорвался сквозь стену копий! {baseOutcome.Summary}");
        }

        private ChallengeOutcome RunBlimGaze(
            CharacterRole blim,
            DifficultySettings difficulty,
            IChallengePrompt prompt)
        {
            int patience = blim is SeriousCharacter serious
                ? Math.Min(serious.PatienceThreshold, difficulty.PatienceLimit)
                : difficulty.PatienceLimit;

            prompt.ShowChallengeBanner(
                "Испытание Блима: Сквозь «хмурю»",
                $"Вокруг Блима кружит розовая буря. Он требует: «Я же тебе показываю! Смотри куда я смотрю!». Порог терпения: {patience}.");

            var allSteps = new (string Signal, int TargetIndex, string Hint)[]
            {
                ("Блим резко повернулся в сторону тихого сквозняка ВЛЕВО. «Смотри туда!»", 0, "Стрелка взгляда Блима: ВЛЕВО."),
                ("Розовый шлейф тянется ВПРАВО, туда, где светлее. «Я же тебе показываю!»", 2, "Стрелка взгляда Блима: ВПРАВО."),
                ("Блим прищурился и уставился прямо ВПЕРЁД — пространство готово раскрыться.", 1, "Стрелка взгляда Блима: ПРЯМО."),
                ("Блим качнул головой ВЛЕВО: «Ты вообще следишь за мной?!»", 0, "Стрелка взгляда Блима: ВЛЕВО."),
                ("Финальный резкий взгляд ВПРАВО — поймай его прямо сейчас!", 2, "Стрелка взгляда Блима: ВПРАВО.")
            };
            int stepCount = difficulty.Level switch { DifficultyLevel.Easy => 3, DifficultyLevel.Hard => 5, _ => 4 };

            string[] gazeOptions = { "Повернуться влево", "Смотреть прямо", "Повернуться вправо" };
            int mistakes = 0;

            for (int i = 0; i < stepCount; i++)
            {
                var (signal, targetIndex, hint) = allSteps[i];
                prompt.ShowChallengeMessage(signal, hint);
                int choice = prompt.AskChallengeOption("Куда ты поворачиваешься?", gazeOptions);

                if (choice == targetIndex)
                {
                    prompt.ShowChallengeMessage("Пространство перед Блимом мягко раскрывается! Он слегка кивает.");
                }
                else
                {
                    mistakes++;
                    prompt.ShowChallengeMessage($"Блим надулся ещё сильнее! (Ошибок: {mistakes}/{patience})");
                    if (mistakes >= patience)
                    {
                        return new ChallengeOutcome(false, -18, "Терпение Блима лопнуло, и буря «хмуря» отбросила тебя назад!");
                    }
                }
            }

            ChallengeOutcome baseOutcome = blim.RunChallenge(difficulty);
            return new ChallengeOutcome(
                true,
                Math.Max(0, baseOutcome.MoodDelta - mistakes * 4),
                $"Буря рассеялась! Блим: «Спасибо, что обратил на меня внимание». {baseOutcome.Summary}");
        }

        private ChallengeOutcome RunNanoEscort(
            CharacterRole nano,
            DifficultySettings difficulty,
            IChallengePrompt prompt)
        {
            prompt.ShowChallengeBanner(
                "Испытание Нано: Сопровождение непоседы",
                "Жёлтый Нано очень быстрый и легко отвлекается. Иди рядом с ним к точке сбора, а если он убежит — следи за стрелкой!");

            string[] step1Options =
            {
                "Идти спокойно рядом с Нано в его темпе",
                "Побежать в другую сторону проверить угол карты"
            };

            prompt.ShowChallengeMessage(
                "Нано: «Пошли! Только не отставай, а то я опять забуду, куда бежать!»",
                "Если отстать, появится стрелка-указатель на Нано.");

            int firstChoice = prompt.AskChallengeOption("Как ты поведёшь Нано?", step1Options);

            if (firstChoice == 0)
            {
                prompt.ShowChallengeMessage("Вы идёте бок о бок по белому пространству. Нано доволен и не теряется!");
            }
            else
            {
                prompt.ShowChallengeMessage(
                    "Ой! Нано рванул вперёд! В углу мигает жёлтая стрелка, отслеживающая его.",
                    "Можно догнать его или просто постоять немного на месте.");

                string[] chaseOptions =
                {
                    "Постоять спокойно и подождать — пусть сам вернётся",
                    "Погнаться за Нано изо всех сил"
                };

                int chaseChoice = prompt.AskChallengeOption("Что сделаешь?", chaseOptions);
                prompt.ShowChallengeMessage(chaseChoice == 0
                    ? "Ты спокойно ждёшь. Через секунду Нано сам прибегает обратно и гордо кричит: «Я первый!»"
                    : "Ты еле-еле загоняешь хихикающего Нано обратно к дороге — уф, какой он быстрый!");
            }

            ChallengeOutcome baseOutcome = nano.RunChallenge(difficulty);
            int penalty = firstChoice == 1 ? 3 : 0;
            return new ChallengeOutcome(
                true,
                Math.Max(5, baseOutcome.MoodDelta - penalty),
                $"Нано благополучно дошёл до компании! {baseOutcome.Summary}");
        }

        private ChallengeOutcome RunDapHills(
            CharacterRole dap,
            DifficultySettings difficulty,
            IChallengePrompt prompt)
        {
            prompt.ShowChallengeBanner(
                "Испытание Дапа: Холмы на белом пути",
                "Дап в отличном настроении, но по дороге к друзьям прямо под ногами вырастают белые холмы!");

            var allHills = new (string EventText, int BestOption, string Hint)[]
            {
                ("Перед вами вырос первый высокий холм! Дап радостно перекатывается: «Вместе мы справимся!»", 0, "Поддержи Дапа и перекатитесь вместе."),
                ("Сразу два холма перекрыли тропинку к регистрации!", 1, "Синхронный прыжок с Дапом даст ускорение."),
                ("Последний крутой холм прямо у подиума — Дап подмигивает тебе!", 0, "Перекатитесь вместе, чтобы не сбавлять темп.")
            };
            int hillCount = difficulty.Level == DifficultyLevel.Hard ? 3 : 2;

            string[] options =
            {
                "Поддержать Дапа и перекатиться вместе через склон",
                "Прыгнуть синхронно с Дапом: «Раз-два-три!»",
                "Остановиться и ждать, пока холм исчезнет"
            };

            int stumbles = 0;
            for (int i = 0; i < hillCount; i++)
            {
                var (eventText, bestOption, hint) = allHills[i];
                prompt.ShowChallengeMessage(eventText, difficulty.AlwaysShowHints ? hint : null);
                int choice = prompt.AskChallengeOption("Как преодолеть холм?", options);

                if (choice == bestOption)
                {
                    prompt.ShowChallengeMessage("Ура! Холм остался позади, а Дап светится от радости!");
                }
                else
                {
                    stumbles++;
                    prompt.ShowChallengeMessage("Немного замешкались, но Дап весело подбадривает тебя: «Вместе мы справимся!»");
                }
            }

            ChallengeOutcome baseOutcome = dap.RunChallenge(difficulty);
            return new ChallengeOutcome(
                true,
                Math.Max(5, baseOutcome.MoodDelta - stumbles * 3),
                $"Вы весело преодолели все холмы! {baseOutcome.Summary}");
        }
    }
}

