using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Creation of a package draft from media files (without the user interface).
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class MediaFolderWizardTests
{
    /// <summary>
    /// Creates files without creating them on the disk.
    /// </summary>
    private static List<MediaFile> CreateFiles(params IEnumerable<string> names)
    {
        var files = names.Select(name => new MediaFile($"C:/media/{name}", MediaFormats.TryGetContentType(name)!, 100_000, name.Split('/')[..^1])).ToList();
        files.Sort(MediaFolderScanner.Compare);
        return files;
    }

    /// <summary>
    /// Names like in the user's package: film01_1.jpg ... film88_6.jpg.
    /// </summary>
    private static IEnumerable<string> FilmNames(int count = 88, int frames = 6) =>
        Enumerable.Range(1, count).SelectMany(film => Enumerable.Range(1, frames).Select(frame => $"film{film:00}_{frame}.jpg"));

    private static string Describe(GroupingResult result) => string.Join("; ", result.Groups.Select(group => $"{group.Title}={string.Join(",", group.Files.Select(file => file.Title))}"));

    private static string[] GetFrames(DraftQuestion question) =>
        [.. question.Model.Parameters[QuestionParameterNames.Question].ContentValue!.Where(item => item.IsRef).Select(item => item.Value)];

    #region Order

    [Test]
    public void Files_GoInNaturalOrder()
    {
        var files = CreateFiles("film10_1.jpg", "film2_10.jpg", "film2_9.jpg", "Папка 10/1.jpg", "Папка 9/2.jpg", "Папка 9/01.jpg", "Папка 9/Вложенная/1.jpg");

        Assert.That(
            files.Select(file => file.ToString()),
            Is.EqualTo(new[] { "film2_9.jpg", "film2_10.jpg", "film10_1.jpg", "Папка 9/01.jpg", "Папка 9/2.jpg", "Папка 9/Вложенная/1.jpg", "Папка 10/1.jpg" }));
    }

    #endregion

    #region Frame names

    [TestCase("film01_1", "film01", 1)]
    [TestCase("film01-12", "film01", 12)]
    [TestCase("1-2", "1", 2)]
    [TestCase("1_02", "1", 2)]
    [TestCase("Титаник 3", "Титаник", 3)]
    [TestCase("Титаник (4)", "Титаник", 4)]
    [TestCase("Титаник2", "Титаник", 2)]
    [TestCase("вопрос 3 кадр 2", "вопрос 3", 2)]
    [TestCase("q3f2", "q3", 2)]
    [TestCase("01a", "01", 1)]
    [TestCase("12 в", "12", 3)]
    [TestCase("1-2-3-4", "1-2-3", 4)]
    [TestCase("7", "", 7)]
    [TestCase("Человек из стали (2013)", "Человек из стали (2013)", null)]
    [TestCase("IMG_2034", "IMG_2034", null)]
    [TestCase("Титаник", "Титаник", null)]
    public void FrameName_IsParsed(string title, string key, int? frame) => Assert.That(FrameName.Parse(title), Is.EqualTo(new FrameName(key, frame)));

    #endregion

    #region Grouping

    [Test]
    public void UserFiles_AreGrouped_ByName()
    {
        var result = new GroupCorrections().Group(CreateFiles(FilmNames().Reverse()));

        Assert.That(result.Mode, Is.EqualTo(GroupingMode.ByName));
        Assert.That(result.FilesPerQuestion, Is.EqualTo(6));
        Assert.That(result.Groups, Has.Count.EqualTo(88));
        Assert.That(result.Groups.Select(group => group.Number), Is.EqualTo(Enumerable.Range(1, 88)));
        Assert.That(result.Groups[9].Files.Select(file => file.Name), Is.EqualTo(Enumerable.Range(1, 6).Select(frame => $"film10_{frame}.jpg")));
    }

    [TestCase("1-1.jpg 1-2.jpg 1-3.jpg 2-1.jpg 2-2.jpg", "1=1-1,1-2,1-3; 2=2-1,2-2")]
    [TestCase("Титаник 1.jpg|Титаник 2.jpg|Аватар 1.jpg|Аватар 2.jpg|Олдбой.jpg", "Аватар=Аватар 1,Аватар 2; Олдбой=Олдбой; Титаник=Титаник 1,Титаник 2")]
    [TestCase("Титаник (1).png|Титаник (2).png|Аватар (1).png|Аватар (2).png", "Аватар=Аватар (1),Аватар (2); Титаник=Титаник (1),Титаник (2)")]
    [TestCase("01a.jpg 01b.jpg 02a.jpg 02b.jpg 02c.jpg", "01=01a,01b; 02=02a,02b,02c")]
    [TestCase("q1f1.jpg q1f2.jpg q2f1.jpg q2f2.jpg", "q1=q1f1,q1f2; q2=q2f1,q2f2")]
    public void NumberedNames_AreGrouped(string names, string expected)
    {
        var result = new GroupCorrections().Group(CreateFiles(names.Split(names.Contains('|') ? '|' : ' ')));

        Assert.That(result.Mode, Is.EqualTo(GroupingMode.ByName));
        Assert.That(Describe(result), Is.EqualTo(expected));
    }

    [Test]
    public void SequelsOfMovies_AreDifferentQuestions()
    {
        // Numbers are parts of titles here
        var result = new GroupCorrections().Group(CreateFiles("Форсаж 7.jpg", "Форсаж 8.jpg", "Крик 3.jpg", "Титаник.jpg", "Терминатор 2.jpg"));

        Assert.That(result.Mode, Is.EqualTo(GroupingMode.SingleFile));
        Assert.That(result.Groups.Select(group => group.Title), Is.EqualTo(new[] { "Крик 3", "Терминатор 2", "Титаник", "Форсаж 7", "Форсаж 8" }));
    }

    [Test]
    public void FolderPerQuestion_IsDetected()
    {
        var result = new GroupCorrections().Group(CreateFiles("01/1.jpg", "01/2.jpg", "02/1.jpg", "02/2.jpg", "02/3.jpg", "10/1.jpg", "cover.jpg"));

        Assert.That(result.Mode, Is.EqualTo(GroupingMode.ByFolder));
        Assert.That(Describe(result), Is.EqualTo("01=1,2; 02=1,2,3; 10=1"));
        Assert.That(result.Unused.Select(file => file.Name), Is.EqualTo(new[] { "cover.jpg" }));
    }

    [Test]
    public void ThemeAndQuestionFolders_AreDetected()
    {
        var result = new GroupCorrections().Group(CreateFiles("Комедии/Маска/x.jpg", "Комедии/Маска/y.jpg", "Комедии/Полицейская академия/z.jpg", "Драмы/Олдбой/a.jpg", "Драмы/Олдбой/b.jpg"));

        Assert.That(result.Mode, Is.EqualTo(GroupingMode.ByFolder));
        Assert.That(result.Groups.Select(group => $"{group.ThemeFolder}/{group.Title}"), Is.EqualTo(new[] { "Драмы/Олдбой", "Комедии/Маска", "Комедии/Полицейская академия" }));
    }

    [Test]
    public void ThemeFolders_WithSeparateQuestions_AreDetected()
    {
        var result = new GroupCorrections().Group(CreateFiles("Флаги/Франция.png", "Флаги/Италия.png", "Столицы/Париж.png", "Столицы/Рим.png"));
        Assert.That(result.Mode, Is.EqualTo(GroupingMode.SingleFile));
        Assert.That(result.Groups.Select(group => $"{group.ThemeFolder}/{group.Title}"), Is.EqualTo(new[] { "Столицы/Париж", "Столицы/Рим", "Флаги/Италия", "Флаги/Франция" }));

        result = new GroupCorrections().Group(CreateFiles("Раунд 1/Флаги/Франция.png", "Раунд 1/Флаги/Италия.png", "Раунд 2/Столицы/Париж.png"));
        Assert.That(result.Mode, Is.EqualTo(GroupingMode.SingleFile));
        Assert.That(result.Groups[0].RoundFolder, Is.EqualTo("Раунд 1"));

        result = new GroupCorrections().Group(CreateFiles("Тема 1/1.jpg", "Тема 1/2.jpg", "Тема 2/1.jpg", "Тема 2/2.jpg"));
        Assert.That(result.Mode, Is.EqualTo(GroupingMode.SingleFile), "The word «тема» in names of folders");
    }

    [Test]
    public void NumberedNames_InsideThemeFolders_AreDetected()
    {
        var result = new GroupCorrections().Group(CreateFiles("Комедии/film1_1.jpg", "Комедии/film1_2.jpg", "Комедии/film2_1.jpg", "Комедии/film2_2.jpg", "Драмы/film1_1.jpg", "Драмы/film1_2.jpg", "Драмы/film2_1.jpg", "Драмы/film2_2.jpg"));

        Assert.That(result.Mode, Is.EqualTo(GroupingMode.ByName));
        Assert.That(result.Groups, Has.Count.EqualTo(4), "Equal names in different folders are different questions");
        Assert.That(result.Groups[0].ThemeFolder, Is.EqualTo("Драмы"));
    }

    [Test]
    public void SuccessiveFiles_AreGrouped_ByNumberOfAnswers()
    {
        var files = CreateFiles(Enumerable.Range(1, 528).Select(index => $"IMG_{index:0000}.jpg"));

        Assert.That(new GroupCorrections().Group(files).Mode, Is.EqualTo(GroupingMode.SingleFile), "Nothing is known about the number of questions");

        var result = new GroupCorrections().Group(files, expectedCount: 88);
        Assert.That(result.Mode, Is.EqualTo(GroupingMode.FixedCount));
        Assert.That(result.FilesPerQuestion, Is.EqualTo(6));
        Assert.That(result.Groups[1].Files[0].Name, Is.EqualTo("IMG_0007.jpg"));

        // One frame is missing: it will be corrected by the user
        result = new GroupCorrections().Group(files[1..], expectedCount: 88);
        Assert.That((result.Mode, result.FilesPerQuestion, result.Groups.Count), Is.EqualTo((GroupingMode.FixedCount, 6, 88)));

        // 20 pictures and 12 answers do not mean two pictures per question
        Assert.That(new GroupCorrections().Group(files[..20], expectedCount: 12).Mode, Is.EqualTo(GroupingMode.SingleFile));
    }

    [Test]
    public void LeadingZeros_DoNotMatter()
    {
        var result = new GroupCorrections().Group(CreateFiles("film5_1.jpg", "film05_2.jpg", "film5_03.jpg", "film10_1.jpg", "film010_2.jpg"));
        Assert.That(result.Groups.Select(group => (group.Number, group.Files.Count)), Is.EqualTo(new (int?, int)[] { (5, 3), (10, 2) }));
    }

    [Test]
    public void NumberOfAnswers_HelpsToChooseMode()
    {
        // Two sequences look like two questions, but there is an answer for every file
        var files = CreateFiles("комедия1.jpg", "комедия2.jpg", "комедия3.jpg", "драма1.jpg", "драма2.jpg", "драма3.jpg");
        Assert.That(new GroupCorrections().Group(files).Mode, Is.EqualTo(GroupingMode.ByName));
        Assert.That(new GroupCorrections().Group(files, expectedCount: 6).Mode, Is.EqualTo(GroupingMode.SingleFile));

        var folders = CreateFiles("Титаник/постер.jpg", "Титаник/корабль.jpg", "Маска/зелёный.jpg", "Маска/танец.jpg");
        Assert.That(new GroupCorrections().Group(folders, expectedCount: 2).Mode, Is.EqualTo(GroupingMode.ByFolder));
        Assert.That(new GroupCorrections().Group(folders, expectedCount: 4).Mode, Is.EqualTo(GroupingMode.SingleFile));
    }

    [Test]
    public void SelectedMode_IsUsed()
    {
        var files = CreateFiles(FilmNames(4, 3));

        Assert.That(new GroupCorrections().Group(files, GroupingMode.SingleFile).Groups, Has.Count.EqualTo(12));
        Assert.That(new GroupCorrections().Group(files, GroupingMode.FixedCount, 5).Groups.Select(group => group.Files.Count), Is.EqualTo(new[] { 5, 5, 2 }));
        Assert.That(new GroupCorrections().Group(files, GroupingMode.ByFolder).Groups, Is.Empty);
        Assert.That(new GroupCorrections().Group([], GroupingMode.Auto).Groups, Is.Empty);
    }

    [Test]
    public void Corrections_AreKept_AfterRegrouping()
    {
        var files = CreateFiles(FilmNames(3, 3));
        var corrections = new GroupCorrections();

        Move(0, 2, 1);
        Move(2, 0, -1);
        Assert.That(Describe(Group()), Is.EqualTo("film01=film01_1,film01_2; film02=film01_3,film02_1,film02_2,film02_3,film03_1; film03=film03_2,film03_3"));

        var excluded = Group().Groups[1].Files[1];
        corrections.Exclude(Group(), excluded);
        Assert.That(corrections.IsExcluded(excluded), Is.True);
        Assert.That(Group().Groups[1].Files.Select(file => file.Title), Is.EqualTo(new[] { "film01_3", "film02_2", "film02_3", "film03_1" }));

        // Files are identified by their paths: the same folder can be read again
        files = CreateFiles(FilmNames(3, 3));
        Assert.That(Group().Groups.Select(group => group.Files.Count), Is.EqualTo(new[] { 2, 4, 2 }));

        corrections.Restore(files[3]);
        corrections.ClearMoves();
        Assert.That(corrections.HasMoves, Is.False);
        Assert.That(Group().Groups.Select(group => group.Files.Count), Is.EqualTo(new[] { 3, 3, 3 }));
        Assert.That(corrections.CanMove(Group(), files[0], -1), Is.False, "There is nothing before the first question");
        Assert.That(corrections.CanMove(Group(), files[8], 1), Is.False, "There is nothing after the last question");

        GroupingResult Group() => corrections.Group(files, GroupingMode.ByName, 0, 0);

        void Move(int group, int file, int offset)
        {
            var grouping = Group();
            corrections.MoveToNeighbour(grouping, grouping.Groups[group].Files[file], offset);
        }
    }

    [Test]
    public void File_IsPlaced_BetweenOtherFiles()
    {
        var files = CreateFiles(FilmNames(3, 2));
        var corrections = new GroupCorrections();

        corrections.Place(files[5], files[0], true);
        corrections.Place(files[1], files[2], false);
        Assert.That(Describe(Group()), Is.EqualTo("film01=film01_1,film03_2; film02=film01_2,film02_1,film02_2; film03=film03_1"));

        // The neighbour goes away, the moved file stays where it is
        corrections.Place(files[0], files[4], false);
        Assert.That(Describe(Group()), Is.EqualTo("film01=film03_2; film02=film01_2,film02_1,film02_2; film03=film01_1,film03_1"));

        // The order inside a question
        corrections.Place(files[3], files[1], false);
        Assert.That(Describe(Group()), Does.Contain("film02=film02_2,film01_2,film02_1"));

        GroupingResult Group() => corrections.Group(files, GroupingMode.ByName, 0, 0);
    }

    /// <summary>
    /// Screenshots made one after another: the second question has two extra frames, the fourth one lacks a frame.
    /// </summary>
    [Test]
    public void BorderInSequence_ShiftsAllNextQuestions()
    {
        var files = CreateFiles(Enumerable.Range(1, 20).Select(index => $"Снимок {index:00}.png"));
        var corrections = new GroupCorrections();
        Assert.That(GetSizes(), Is.EqualTo("1-4 5-8 9-12 13-16 17-20"));

        // Files 9 and 10 belong to the second question
        Move(10, -1);
        Assert.That(GetSizes(), Is.EqualTo("1-4 5-10 11-14 15-18 19-20"));

        // The file 18 belongs to the next question
        Move(18, 1);
        Assert.That(GetSizes(), Is.EqualTo("1-4 5-10 11-14 15-17 18-20"));

        // The first border is corrected once more, the next one stays on its place
        Move(9, 1);
        Assert.That(GetSizes(), Is.EqualTo("1-4 5-8 9-12 13-16 17-17 18-20"));
        Assert.That(corrections.HasMoves, Is.True);

        // The last question can be divided
        Move(20, 1);
        Assert.That(GetSizes(), Does.EndWith("18-19 20-20"));
        Assert.That(corrections.CanMove(Group(), files[19], 1), Is.False, "The whole question is not moved forward");

        // An excluded file gives its border to the next one
        corrections.Exclude(Group(), files[17]);
        Assert.That(GetSizes(), Does.EndWith("17-17 19-19 20-20"));

        GroupingResult Group() => corrections.Group(files, GroupingMode.FixedCount, 4, 0);

        void Move(int number, int offset) => corrections.MoveToNeighbour(Group(), files[number - 1], offset);

        string GetSizes() => string.Join(' ', Group().Groups.Select(group => $"{int.Parse(group.Files[0].Title[7..])}-{int.Parse(group.Files[^1].Title[7..])}"));
    }

    [Test]
    public void ExcludedFile_ShiftsSuccessiveFiles()
    {
        var files = CreateFiles(Enumerable.Range(1, 7).Select(index => $"{index}.jpg"));
        var corrections = new GroupCorrections();
        corrections.Exclude(GroupingResult.Empty, files[2]); // An extra screenshot

        var result = corrections.Group(files, GroupingMode.FixedCount, 3, 0);
        Assert.That(result.Groups.Select(group => string.Join(",", group.Files.Select(file => file.Title))), Is.EqualTo(new[] { "1,2,4", "5,6,7" }));
    }

    #endregion

    #region Answers

    [TestCase("РИО / RIO", new[] { "РИО", "RIO" })]
    [TestCase("РИО/RIO", new[] { "РИО", "RIO" })]
    [TestCase("Без лица / Face/Off", new[] { "Без лица", "Face/Off" })]
    [TestCase("Без лица; Face/Off", new[] { "Без лица", "Face/Off" })]
    [TestCase("Титаник", new[] { "Титаник" })]
    public void Answers_AreDivided(string line, string[] expected) => Assert.That(AnswerList.Parse(line).Lines.Single().Answers, Is.EqualTo(expected));

    [Test]
    public void NumberedList_LosesNumbers_ButTitlesWithNumbersAreKept()
    {
        Assert.That(GetFirstAnswers("1. Титаник\n2) Аватар\n3 - Олдбой"), Is.EqualTo(new[] { "Титаник", "Аватар", "Олдбой" }));
        Assert.That(GetFirstAnswers("12 обезьян\n300 спартанцев\n2001: A Space Odyssey\n9"), Is.EqualTo(new[] { "12 обезьян", "300 спартанцев", "2001: A Space Odyssey", "9" }));
        Assert.That(GetFirstAnswers("- Титаник\n- Аватар"), Is.EqualTo(new[] { "Титаник", "Аватар" }));
        Assert.That(AnswerList.Parse("2. Аватар\n1. Титаник\n4. Олдбой").Lines.Select(line => line.Number), Is.EqualTo(new[] { 2, 1, 4 }));

        static IEnumerable<string> GetFirstAnswers(string text) => AnswerList.Parse(text).Lines.Select(line => line.Answers[0]);
    }

    [Test]
    public void EmptyLine_MeansQuestionWithoutAnswer()
    {
        var lines = AnswerList.Parse("\nТитаник\n\nОлдбой\nАватар\n\n").Lines;
        Assert.That(lines.Select(line => line.Answers.Count), Is.EqualTo(new[] { 1, 0, 1, 1 }));

        lines = AnswerList.Parse("Титаник\n\nОлдбой\n\nАватар\n").Lines;
        Assert.That(lines.Select(line => line.Answers.Count), Is.EqualTo(new[] { 1, 1, 1 }), "All lines are separated by empty ones");
        Assert.That(lines[1].Line, Is.EqualTo(3));
    }

    [Test]
    public void CopiedCells_AreRead_WithoutHeader()
    {
        var list = AnswerList.Parse("1\tРИО\tRIO\n2\tФонтан\tThe Fountain\n");

        Assert.That(list.Columns.Select(column => column.Kind), Is.EqualTo(new[] { TableColumnKind.Number, TableColumnKind.Answer, TableColumnKind.Answer }));
        Assert.That(list.Lines[1].Answers, Is.EqualTo(new[] { "Фонтан", "The Fountain" }));
        Assert.That(list.Lines[1].Number, Is.EqualTo(2));
    }

    [Test]
    public void CopiedCells_AreRead_WithHeader()
    {
        const string text = "Тема\tРусское название\tEnglish title\tКомментарий\tРежиссёр\nКомедии\tМаска\tThe Mask\t1994 год\tРассел\n\tПолицейская академия\tPolice Academy\t\t\nДрамы\tОлдбой\tOldboy\t\t\n";
        var list = AnswerList.Parse(text);

        Assert.That(list.HasHeader, Is.True);
        Assert.That(list.Lines.Select(line => line.Theme), Is.EqualTo(new[] { "Комедии", "Комедии", "Драмы" }));
        Assert.That(list.Lines[0].Answers, Is.EqualTo(new[] { "Маска", "The Mask" }));
        Assert.That(list.Lines[0].Comment, Is.EqualTo("1994 год"));
        Assert.That(list.Columns[4].Kind, Is.EqualTo(TableColumnKind.Ignore));

        list = AnswerList.Parse(text, [TableColumnKind.Theme, TableColumnKind.Answer, TableColumnKind.Ignore, TableColumnKind.Comment, TableColumnKind.Comment]);
        Assert.That(list.Lines[0].Answers, Is.EqualTo(new[] { "Маска" }));
        Assert.That(list.Lines[0].Comment, Is.EqualTo("1994 год\nРассел"));

        // An unknown header above answers, the title is above the header
        list = AnswerList.Parse("Мои фильмы\t\t\n№\tОригинал\tТема\n1\tOldboy\tДрамы\n");
        Assert.That(list.Columns.Select(column => column.Kind), Is.EqualTo(new[] { TableColumnKind.Number, TableColumnKind.Answer, TableColumnKind.Theme }));
        Assert.That((list.Lines.Single().Answers[0], list.Lines[0].Line), Is.EqualTo(("Oldboy", 3)));
    }

    [Test]
    public void Answers_AreMatched_ByNumberOfFiles()
    {
        // Files of the second and the fourth films have not been prepared yet
        var groups = new GroupCorrections().Group(CreateFiles("film01_1.jpg", "film01_2.jpg", "film03_1.jpg", "film03_2.jpg", "film05_1.jpg", "film05_2.jpg")).Groups;
        var answers = AnswerList.Parse("Первый\nВторой\nТретий\nЧетвёртый\nПятый").Lines;

        var (questions, matching) = AnswerMatcher.Match(groups, answers);
        Assert.That(matching, Is.EqualTo(AnswerMatching.ByNumber));
        Assert.That(questions.Select(question => $"{question.Number}:{question.Group?.Title}:{question.Answer?.Answers[0]}"), Is.EqualTo(new[] { "1:film01:Первый", "2::Второй", "3:film03:Третий", "4::Четвёртый", "5:film05:Пятый" }));

        (questions, matching) = AnswerMatcher.Match(groups, answers, AnswerMatching.ByOrder);
        Assert.That(matching, Is.EqualTo(AnswerMatching.ByOrder));
        Assert.That(questions[1].Group!.Title, Is.EqualTo("film03"));
        Assert.That(questions[1].Answer!.Answers[0], Is.EqualTo("Второй"));

        // The list contains only existing films
        (questions, matching) = AnswerMatcher.Match(groups, AnswerList.Parse("Первый\nТретий\nПятый").Lines);
        Assert.That(matching, Is.EqualTo(AnswerMatching.ByOrder));
        Assert.That(questions, Has.Count.EqualTo(3));
    }

    [Test]
    public void Answers_AreTaken_FromNames()
    {
        var groups = new GroupCorrections().Group(CreateFiles("01_Титаник.jpg", "02_Человек_из_стали.jpg", "03_12 обезьян.jpg")).Groups;
        Assert.That(MediaPackagePlanner.GetAnswersFromNames(groups).Select(line => line.Answers[0]), Is.EqualTo(new[] { "Титаник", "Человек из стали", "12 обезьян" }));

        groups = new GroupCorrections().Group(CreateFiles("12 обезьян/a.jpg", "Титаник; Titanic/b.jpg"), GroupingMode.ByFolder).Groups;
        Assert.That(MediaPackagePlanner.GetAnswersFromNames(groups).Select(line => string.Join("|", line.Answers)), Is.EqualTo(new[] { "12 обезьян", "Титаник|Titanic" }));
    }

    #endregion

    #region Distribution

    [TestCase(22, 4, new[] { 6, 6, 5, 5 })]
    [TestCase(22, 5, new[] { 5, 5, 4, 4, 4 })]
    [TestCase(3, 5, new[] { 1, 1, 1 })]
    [TestCase(6, 1, new[] { 6 })]
    public void Themes_AreSplit(int total, int count, int[] expected) => Assert.That(QuestionDistribution.Split(total, count), Is.EqualTo(expected));

    [Test]
    public void Sizes_AreFitted()
    {
        Assert.That(QuestionDistribution.Fit([6, 6, 5, 5], 22), Is.EqualTo(new[] { 6, 6, 5, 5 }));
        Assert.That(QuestionDistribution.Fit([6], 20), Is.EqualTo(new[] { 6, 6, 6, 2 }));
        Assert.That(QuestionDistribution.Fit([6, 6, 5, 5], 10), Is.EqualTo(new[] { 6, 4 }));
        Assert.That(QuestionDistribution.TryParseSizes("6, 6,5 5"), Is.EqualTo(new[] { 6, 6, 5, 5 }));
        Assert.That(QuestionDistribution.TryParseSizes("6, x"), Is.Null);
        Assert.That(QuestionDistribution.TryParseSizes("0"), Is.Null);
        Assert.That(QuestionDistribution.TryParseSizes(" "), Is.Null);
    }

    [Test]
    public void Structure_IsSuggested()
    {
        Assert.That(QuestionDistribution.SuggestQuestionsPerTheme(88), Is.EqualTo(4));
        Assert.That(QuestionDistribution.SuggestQuestionsPerTheme(100), Is.EqualTo(5));
        Assert.That(QuestionDistribution.SuggestQuestionsPerTheme(3), Is.EqualTo(3));
        Assert.That(QuestionDistribution.SuggestQuestionsPerTheme(31), Is.EqualTo(5));
        Assert.That(QuestionDistribution.SuggestRoundCount(22), Is.EqualTo(4));
        Assert.That(QuestionDistribution.SuggestRoundCount(0), Is.EqualTo(1));
    }

    [Test]
    public void Shuffle_IsRepeatable()
    {
        var first = Enumerable.Range(1, 20).ToList();
        var second = first.ToList();
        var third = first.ToList();

        QuestionDistribution.Shuffle(first, 1);
        QuestionDistribution.Shuffle(second, 1);
        QuestionDistribution.Shuffle(third, 2);

        Assert.That(first, Is.EqualTo(second));
        Assert.That(first, Is.Not.EqualTo(third));
        Assert.That(first, Is.EquivalentTo(Enumerable.Range(1, 20)));

        // The order must be the same on all computers and in all future versions
        Assert.That(first.Take(5), Is.EqualTo(FirstShuffledItems));
    }

    private static readonly int[] FirstShuffledItems = [18, 12, 3, 20, 17];

    #endregion

    #region Draft

    private static MediaPackageOptions CreateOptions(int questionsPerTheme = 4, int rounds = 4) =>
        new() { Structure = new StructureOptions { QuestionsPerTheme = questionsPerTheme, RoundCount = rounds } };

    private static AnswerList CreateAnswers(int count) => AnswerList.Parse(string.Join('\n', Enumerable.Range(1, count).Select(index => $"Фильм {index} / Movie {index}")));

    private static PackageDraft Build(MediaPackageOptions options, int films = 88, int? answers = null) =>
        MediaPackagePlanner.Build(new GroupCorrections().Group(CreateFiles(FilmNames(films))).Groups, CreateAnswers(answers ?? films), options);

    [Test]
    public void UserPackage_HasRequiredStructure()
    {
        var draft = Build(CreateOptions());

        Assert.That(draft.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "1-й раунд", "2-й раунд", "3-й раунд", "4-й раунд" }));
        Assert.That(draft.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 6, 6, 5, 5 }));
        Assert.That(draft.Themes.Select(theme => theme.Model.Name), Is.EqualTo(Enumerable.Range(1, 22).Select(number => $"Тема {number}")));

        for (var round = 1; round <= 4; round++)
        {
            foreach (var theme in draft.Rounds[round - 1].Themes)
            {
                Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300, 400 }.Select(price => price * round)));
            }
        }

        foreach (var (index, question) in draft.Questions.Index())
        {
            var body = question.Model.Parameters[QuestionParameterNames.Question].ContentValue!;
            Assert.That(question.Model.Right, Is.EqualTo(new[] { $"Фильм {index + 1}", $"Movie {index + 1}" }));
            Assert.That(body.Select(item => item.Value), Is.EqualTo(Enumerable.Range(1, 6).Select(frame => $"film{index + 1:00}_{frame}.jpg")));
            Assert.That(body.All(item => item is { Type: ContentTypes.Image, IsRef: true, WaitForFinish: true } && item.Duration == TimeSpan.FromSeconds(5)), Is.True);
        }

        Assert.That(draft.Problems, Is.Empty);
        Assert.That(draft.Media.Files, Has.Count.EqualTo(528));
    }

    [Test]
    public void MissingAnswers_AreReported()
    {
        var draft = Build(CreateOptions(), answers: 86);

        Assert.That(draft.Problems.Select(problem => problem.Message), Is.EqualTo(new[] { "Нет ответа: 2 вопроса (№ 87, 88)" }));
        Assert.That(draft.Problems[0].Question, Is.SameAs(draft.Questions.ElementAt(86)));
        Assert.That(draft.Questions.Last().Model.Right, Is.EqualTo(new[] { "" }));
    }

    [Test]
    public void ExtraAnswers_CreateQuestionsWithoutFiles_OrAreReported()
    {
        var draft = Build(CreateOptions(), answers: 90);
        Assert.That(draft.Questions.Count(), Is.EqualTo(90));
        Assert.That(draft.Problems[0].Message, Does.StartWith("Нет файлов: 2 вопроса (№ 89, 90)"));
        Assert.That(draft.Questions.Last().Model.Parameters[QuestionParameterNames.Question].ContentValue![0].Value, Is.EqualTo("Кадры ещё не добавлены"));

        draft = Build(CreateOptions() with { CreateWithoutFiles = false }, answers: 90);
        Assert.That(draft.Questions.Count(), Is.EqualTo(88));
        Assert.That(draft.Problems[0].Message, Is.EqualTo("Нет файлов, ответы не использованы: 89. Фильм 89, 90. Фильм 90"));
    }

    [Test]
    public void UnusualNumberOfFiles_And_RepeatedAnswers_AreReported()
    {
        var files = CreateFiles(FilmNames(6, 6).Where(name => name != "film03_4.jpg"));
        var draft = MediaPackagePlanner.Build(new GroupCorrections().Group(files).Groups, AnswerList.Parse("А\nБ\nВ\nГ\nа\nЕ"), CreateOptions());

        Assert.That(draft.Problems.Select(problem => problem.Message), Is.EquivalentTo(new[]
        {
            "Вопрос 3 («film03»): 5 файлов, а в остальных 6",
            "Ответ «А» повторяется: № 1, 5",
        }));

        Assert.That(draft.Questions.ElementAt(2).Problems, Has.Count.EqualTo(1));

        // Secrets without a question do not need answers
        draft = Build(CreateOptions() with { QuestionType = QuestionTypes.SecretNoQuestion }, 3, 0);
        Assert.That(draft.Problems, Is.Empty);
        Assert.That(Build(CreateOptions(), 3, 0).Problems.Single().Message, Is.EqualTo("Нет ответа: 3 вопроса (№ 1, 2, 3)"));
    }

    /// <summary>
    /// Whatever the user does, every file stays in exactly one question. The seed is fixed, so the same corrections are checked every time.
    /// </summary>
    [Test]
    public void Corrections_NeverLoseFiles()
    {
        string[][] sources =
        [
            [.. FilmNames(6, 4)],
            [.. Enumerable.Range(1, 23).Select(index => $"IMG_{index:0000}.jpg")],
            [.. Enumerable.Range(1, 5).SelectMany(film => Enumerable.Range(1, 3).Select(frame => $"Тема {film % 2}/Фильм {film}/{frame}.jpg"))],
        ];

        for (var seed = 1; seed <= 200; seed++)
        {
            var random = new Random(seed);
            var files = CreateFiles(sources[seed % sources.Length]);
            var corrections = new GroupCorrections();
            var (mode, count, answers) = (GroupingMode.Auto, 4, seed % 2 == 0 ? 6 : 0);

            for (var step = 0; step < 30; step++)
            {
                var result = corrections.Group(files, mode, count, answers);
                var used = result.Groups.SelectMany(group => group.Files).Concat(result.Unused).ToArray();
                Assert.That(used, Is.EquivalentTo(files.Where(file => !corrections.IsExcluded(file))), $"Seed {seed}, step {step}");
                Assert.That(result.Groups.Select(group => group.Files.Count), Has.None.Zero);

                var (file, other) = (files[random.Next(files.Count)], files[random.Next(files.Count)]);

                switch (random.Next(8))
                {
                    case 0:
                        corrections.Exclude(result, file);
                        break;

                    case 1:
                        corrections.Restore(file);
                        break;

                    case 2:
                        corrections.Place(file, other, random.Next(2) == 0);
                        break;

                    case 3:
                        (mode, count) = ((GroupingMode)random.Next(5), random.Next(1, 7));
                        break;

                    default:
                        var offset = random.Next(2) == 0 ? -1 : 1;

                        if (corrections.CanMove(result, file, offset))
                        {
                            corrections.MoveToNeighbour(result, file, offset);
                            Assert.That(corrections.HasMoves, Is.True);
                        }

                        break;
                }
            }

            corrections.Clear();
            Assert.That(corrections.HasMoves, Is.False);
            Assert.That(Describe(corrections.Group(files)), Is.EqualTo(Describe(new GroupCorrections().Group(files))));
        }

        static string Describe(GroupingResult result) => string.Join(" | ", result.Groups.Select(group => string.Join(' ', group.Files.Select(file => file.Name))));
    }

    [Test]
    public void Limits_AreChecked()
    {
        var files = new[] { ("1.jpg", 2_500_000L), ("2.jpg", 100L), ("3.mp3", 6_000_000L), ("4.m4a", 100L), ("5.mp4", 120_000_000L) }
            .Select(file => new MediaFile($"C:/{file.Item1}", MediaFormats.TryGetContentType(file.Item1)!, file.Item2))
            .ToArray();

        var groups = new GroupCorrections().Group(files, GroupingMode.SingleFile).Groups;
        var draft = MediaPackagePlanner.Build(groups, CreateAnswers(5), CreateOptions());
        var messages = draft.Problems.Select(problem => problem.Message).ToArray();

        Assert.That(messages, Has.Some.StartsWith("Больше рекомендуемого размера 1 МБ: 1 файл: 1.jpg (2,4 МБ). Включите уменьшение картинок"));
        Assert.That(messages, Has.Some.StartsWith("Больше рекомендуемого размера 5 МБ: 1 файл: 3.mp3 (5,7 МБ)"));
        Assert.That(messages, Has.Some.StartsWith("Формат не относится к рекомендуемым, игра может его не воспроизвести: 4.m4a"));
        Assert.That(messages, Has.Some.StartsWith("Файлы занимают 122,5 МБ"));
        Assert.That(draft.Problems.Any(problem => problem.Severity == ProblemSeverity.Error), Is.False);

        draft = MediaPackagePlanner.Build(groups, CreateAnswers(5), CreateOptions() with { HasQualityControl = true, ReducePictures = true });
        Assert.That(draft.Problems.Count(problem => problem.Severity == ProblemSeverity.Error), Is.EqualTo(3), "Limits are strict with quality control; the picture will be reduced");

        // Files are added to a package which is big enough already
        draft = MediaPackagePlanner.Build([groups[0]], CreateAnswers(1), CreateOptions() with { ExistingLength = 99L * 1024 * 1024 });
        Assert.That(draft.Problems.Select(problem => problem.Message), Has.Some.StartsWith("Вместе с файлами пакета получится 101,4 МБ, а игровой сервер принимает пакеты до 100 МБ"));
    }

    [Test]
    public void Presentation_IsConfigurable()
    {
        var options = CreateOptions() with
        {
            QuestionText = "Назовите фильм",
            TotalDuration = TimeSpan.FromSeconds(20),
            BackgroundSound = new MediaFile("C:/music.mp3", ContentTypes.Audio, 1000),
            AnswerPicture = AnswerPicture.LastFrame,
            AnswerSeconds = 25,
            QuestionType = QuestionTypes.ForAll,
        };

        var question = Build(options).Questions.First().Model;
        var body = question.Parameters[QuestionParameterNames.Question].ContentValue!;

        Assert.That(body.Select(item => item.Type), Is.EqualTo(new[] { "text", "audio", "image", "image", "image", "image", "image", "image" }));
        Assert.That(body[0].WaitForFinish, Is.True);
        Assert.That(body[1].WaitForFinish, Is.False, "The sound is played together with pictures");
        Assert.That(body[1].Duration, Is.EqualTo(body[2].Duration), "Otherwise the game would show the first picture until the sound finishes");
        Assert.That(body[2].Duration, Is.EqualTo(TimeSpan.FromSeconds(3.3)));
        Assert.That(question.Parameters[QuestionParameterNames.Answer].ContentValue!.Single().Value, Is.EqualTo("film01_6.jpg"));
        Assert.That(question.Parameters[QuestionParameterNames.AnswerDuration].SimpleValue, Is.EqualTo("25"));
        Assert.That(question.TypeName, Is.EqualTo(QuestionTypes.ForAll));

        question = Build(options with { AnswerPicture = AnswerPicture.LastFrameOnly, QuestionTextMode = QuestionTextMode.Spoken, BackgroundSound = null, TotalDuration = null, ReverseFrames = true }).Questions.First().Model;
        body = question.Parameters[QuestionParameterNames.Question].ContentValue!;
        Assert.That(body.Skip(1).Select(item => item.Value), Is.EqualTo(new[] { "film01_6.jpg", "film01_5.jpg", "film01_4.jpg", "film01_3.jpg", "film01_2.jpg" }));
        Assert.That((body[0].Placement, body[0].WaitForFinish, body[0].Duration.TotalSeconds), Is.EqualTo((ContentPlacements.Replic, false, 5.0)));
        Assert.That(question.Parameters[QuestionParameterNames.Answer].ContentValue!.Single().Value, Is.EqualTo("film01_1.jpg"));
    }

    [Test]
    public void SecretQuestions_GetRequiredParameters()
    {
        var question = Build(CreateOptions() with { QuestionType = QuestionTypes.Secret }).Questions.First().Model;
        Assert.That(question.Parameters.Keys, Is.SupersetOf(new[] { QuestionParameterNames.Theme, QuestionParameterNames.Price, QuestionParameterNames.SelectionMode }));
    }

    [Test]
    public void AudioQuestions_ArePlayedCompletely()
    {
        var groups = new GroupCorrections().Group(CreateFiles("Queen.mp3", "ABBA.mp3")).Groups;
        var options = CreateOptions() with { UseNamesAsAnswers = true, QuestionText = "Кто поёт?" };
        var question = MediaPackagePlanner.Build(groups, AnswerList.Empty, options).Questions.First().Model;
        var sound = question.Parameters[QuestionParameterNames.Question].ContentValue![1];

        Assert.That((sound.Type, sound.Placement, sound.Duration), Is.EqualTo((ContentTypes.Audio, ContentPlacements.Background, TimeSpan.Zero)));
        Assert.That(question.Right, Is.EqualTo(new[] { "ABBA" }));
    }

    [Test]
    public void ShuffledQuestions_KeepAnswers()
    {
        var options = CreateOptions();
        options = options with { Structure = options.Structure with { ShuffleSeed = 3 } };
        var draft = Build(options);

        Assert.That(draft.Questions.Select(question => question.Number), Is.Not.EqualTo(Enumerable.Range(1, 88)));
        Assert.That(draft.Questions.Select(question => question.Number), Is.EquivalentTo(Enumerable.Range(1, 88)));
        Assert.That(draft.Questions.All(question => GetFrames(question)[0] == $"film{question.Number:00}_1.jpg" && question.Model.Right[0] == $"Фильм {question.Number}"), Is.True);
        Assert.That(draft.Rounds[0].Themes[0].Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200, 300, 400 }));
        Assert.That(Build(options).Questions.Select(question => question.Number), Is.EqualTo(draft.Questions.Select(question => question.Number)));
    }

    [Test]
    public void ThemesFromFolders_AreUsed_AndStayInOrder()
    {
        var files = CreateFiles("1 раунд/Комедии/Маска/1.jpg", "1 раунд/Комедии/Полицейская академия/1.jpg", "1 раунд/Драмы/Олдбой/1.jpg", "2 раунд/Комедии/Диктатор/1.jpg");
        var groups = new GroupCorrections().Group(files, GroupingMode.ByFolder).Groups;
        var options = CreateOptions() with { UseNamesAsAnswers = true };
        options = options with { Structure = options.Structure with { ShuffleSeed = 5 } };

        var draft = MediaPackagePlanner.Build(groups, AnswerList.Empty, options);
        Assert.That(draft.Rounds.Select(round => $"{round.Model.Name}: {string.Join(", ", round.Themes.Select(theme => $"{theme.Model.Name} {theme.Questions.Count}"))}"), Is.EqualTo(new[] { "1 раунд: Драмы 1, Комедии 2", "2 раунд: Комедии 1" }));
        Assert.That(draft.Media.Files.Select(file => file.Name), Is.EquivalentTo(new[] { "Маска_1.jpg", "Полицейская академия_1.jpg", "Олдбой_1.jpg", "Диктатор_1.jpg" }), "Files with equal names get names of folders");

        options = options with { Structure = options.Structure with { UseSourceThemes = false, UseSourceRounds = false, RoundCount = 1 } };
        draft = MediaPackagePlanner.Build(groups, AnswerList.Empty, options);
        Assert.That(draft.Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Тема 1" }));
    }

    [Test]
    public void ThemesAndPrices_FromAnswers_AreUsed()
    {
        var answers = AnswerList.Parse("Ответ\tТема\tЦена\nА\tПервая\t50\nБ\tПервая\t70\nВ\tВторая\t\n");
        var draft = MediaPackagePlanner.Build(new GroupCorrections().Group(CreateFiles(FilmNames(3))).Groups, answers, CreateOptions(4, 1));

        Assert.That(draft.Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Первая", "Вторая" }));
        Assert.That(draft.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 50, 70, 100 }));
    }

    [Test]
    public void FinalRound_TakesLastQuestions()
    {
        var options = CreateOptions(5, 2);
        var draft = Build(options with { Structure = options.Structure with { FinalQuestionCount = 7 } }, 57);

        Assert.That(draft.Rounds.Select(round => round.Themes.Count), Is.EqualTo(new[] { 5, 5, 7 }));
        Assert.That(draft.Rounds[2].Model.Type, Is.EqualTo(RoundTypes.Final));
        Assert.That(draft.Rounds[2].Themes.All(theme => theme.Questions.Count == 1 && theme.Questions[0].Model.Price == 0), Is.True);
    }

    [Test]
    public void Numbers_ContinueExistingPackage()
    {
        var options = CreateOptions(4, 1);
        var draft = Build(options with { Structure = options.Structure with { FirstRoundNumber = 5, FirstThemeNumber = 23 } }, 8);

        Assert.That(draft.Rounds.Single().Model.Name, Is.EqualTo("5-й раунд"));
        Assert.That(draft.Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "Тема 23", "Тема 24" }));
        Assert.That(draft.Questions.First().Model.Price, Is.EqualTo(500));
    }

    #endregion

    #region Names and scanning

    [TestCase("йод.PNG", "йод.png")]
    [TestCase("и\u0306од.png", "йод.png")]
    [TestCase("a:b?.jpg", "a_b_.jpg")]
    [TestCase("100%.png", "100.png")]
    [TestCase("  имя. .jpg", "имя.jpg")]
    [TestCase("photo.heic", "photo.jpg")]
    public void FileName_IsMadeSafe(string name, string expected) => Assert.That(DraftMedia.GetSafeName(name), Is.EqualTo(expected));

    [Test]
    public void LongFileName_IsCut()
    {
        var name = DraftMedia.GetSafeName(new string('я', 99) + "\U0001F600" + "abc.jpg");
        Assert.That(name, Is.EqualTo(new string('я', 99) + ".jpg"), "A surrogate pair must not be divided");
    }

    [Test]
    public void EqualNames_BecomeUnique()
    {
        var files = CreateFiles("a/1.jpg", "a/2.jpg", "b/1.jpg", "b/2.JPG", "c/3.jpg", "c/1.mp3");
        var media = new DraftMedia(files);
        var names = files.Select(file => media.Add(file).Name).ToArray();

        Assert.That(names, Is.EqualTo(new[] { "a_1.jpg", "a_2.jpg", "b_1.jpg", "b_2.jpg", "1.mp3", "3.jpg" }));
        Assert.That(media.Add(files[0]).Name, Is.EqualTo("a_1.jpg"), "The same file is added once");
        Assert.That(media.Files, Has.Count.EqualTo(6));
    }

    [Test]
    public void Folder_IsScanned()
    {
        var root = TestEnvironment.CreateFolder();
        Create("Кадры/film02_1.jpg", "Кадры/film01_10.jpg", "Кадры/film01_2.jpg", "Кадры/.hidden.jpg", "Кадры/Thumbs.db", "Кадры/notes.docx", "Кадры/__MACOSX/x.jpg");
        File.WriteAllBytes(Path.Combine(root, "Кадры", "empty.jpg"), []);

        var result = MediaFolderScanner.Scan([root]);
        Assert.That(result.Files.Select(file => file.ToString()), Is.EqualTo(new[] { "film01_2.jpg", "film01_10.jpg", "film02_1.jpg" }), "The only outer folder is not a theme");
        Assert.That(result.Skipped, Is.EquivalentTo(new[] { "notes.docx", "empty.jpg" }));
        Assert.That(result.IsLimited, Is.False);

        Create("Музыка/a.mp3");
        result = MediaFolderScanner.Scan([root]);
        Assert.That(result.Files.Select(file => file.ToString()), Has.Some.EqualTo("Музыка/a.mp3"));

        // Files moved to iCloud are replaced with hidden ones
        File.WriteAllBytes(Path.Combine(root, "Кадры", ".film03_1.jpg.icloud"), [1]);
        File.WriteAllBytes(Path.Combine(root, "Кадры", ".заметки.txt.icloud"), [1]);
        Assert.That(MediaFolderScanner.Scan([root]).NotDownloaded, Is.EqualTo(new[] { "film03_1.jpg" }));

        var separateFiles = MediaFolderScanner.Scan([Path.Combine(root, "Кадры", "film02_1.jpg"), Path.Combine(root, "Кадры", "film01_2.jpg")]);
        Assert.That(separateFiles.Files.Select(file => file.ToString()), Is.EqualTo(new[] { "film01_2.jpg", "film02_1.jpg" }));

        Assert.That(MediaFolderScanner.Scan([Path.Combine(root, "нет такой")]).Files, Is.Empty);
        Assert.That(MediaFolderScanner.Scan([]).Files, Is.Empty);

        void Create(params string[] names)
        {
            foreach (var name in names)
            {
                var path = Path.Combine(root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, TestPackages.Picture);
            }
        }
    }

    #endregion
}
