using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Frames;
using SkiaSharp;
using System.IO.Compression;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Checks titles taken from names of video files.
/// </summary>
internal sealed class FilmTitleTests
{
    // Names of releases
    [TestCase("RIO.2011.1080p.BluRay.x264.mkv", "RIO")]
    [TestCase("Рио.RIO.2011.BDRip.1080p.mkv", "Рио|RIO")]
    [TestCase("Рио (2011) BDRip 1080p.mkv", "Рио")]
    [TestCase("Рио (RIO) 2011 BDRip.mkv", "Рио|RIO")]
    [TestCase("Человек из стали - Man of Steel (2013) WEB-DL 1080p.mkv", "Человек из стали|Man of Steel")]
    [TestCase("Man of Steel - Человек из стали.mp4", "Человек из стали|Man of Steel")]
    [TestCase("[example.org] Самолёты (2013) [1080p].avi", "Самолёты")]
    [TestCase("The_Fountain_2006_BDRip_720p.mp4", "The Fountain")]
    [TestCase("Король Лев.2019.D.BDRip.1.46Gb.avi", "Король Лев")]
    [TestCase("Harry.Potter.and.the.Prisoner.of.Azkaban.2004.2160p.UHD.BluRay.HEVC.mkv", "Harry Potter and the Prisoner of Azkaban")]
    [TestCase("Planet.of.the.Apes.WEB-DLRip.by.Somebody.avi", "Planet of the Apes")]
    [TestCase("Олдбой.Oldboy.2013.HDRip.avi", "Олдбой|Oldboy")]
    [TestCase("Рататуй DVDRip.avi", "Рататуй")]
    // Numbers in titles
    [TestCase("Blade.Runner.2049.2017.1080p.mkv", "Blade Runner 2049")]
    [TestCase("Бегущий по лезвию 2049.mkv", "Бегущий по лезвию 2049")]
    [TestCase("2012 (2009) BDRip.mkv", "2012")]
    [TestCase("1917.2019.BDRip.mkv", "1917")]
    [TestCase("12 обезьян.avi", "12 обезьян")]
    [TestCase("9 рота (2005).avi", "9 рота")]
    [TestCase("Терминатор 2 Судный день Terminator 2 Judgment Day 1991.mkv", "Терминатор 2 Судный день|Terminator 2 Judgment Day")]
    [TestCase("Рокки IV.mkv", "Рокки IV")]
    [TestCase("Такси 2 Taxi 2 (2000).avi", "Такси 2|Taxi 2")]
    // Punctuation
    [TestCase("Mr. Nobody (2009).mkv", "Mr. Nobody")]
    [TestCase("R.I.P.D.2013.720p.mkv", "R.I.P.D.")]
    [TestCase("Миссия невыполнима - Последствия (2018).mkv", "Миссия невыполнима - Последствия")]
    [TestCase("Лило и Стич : Lilo and Stitch.mkv", "Лило и Стич|Lilo and Stitch")]
    [TestCase("01. Моана.mp4", "Моана")]
    [TestCase("rio.2011.mp4", "Rio")]
    // Nothing to remove
    [TestCase("Развод по-американски.mp4", "Развод по-американски")]
    [TestCase("film01.mp4", "Film01")]
    [TestCase("1080p.mp4", "1080p")]
    [TestCase("2010.mp4", "2010")]
    public void Titles_AreTakenFromTheFileName(string fileName, string titles) => Assert.That(string.Join('|', FilmTitle.Parse(fileName)), Is.EqualTo(titles));

    [TestCase("Рио.RIO.2011.BDRip.1080p.mkv", 2011)]
    [TestCase("Blade.Runner.2049.2017.1080p.mkv", 2017)]
    [TestCase("2012 (2009) BDRip.mkv", 2009)]
    [TestCase("1917.mkv", null)]
    [TestCase("Рио.2011.BDRip.1920x1080.mkv", 2011)]
    [TestCase("Рио.1920x1080.mkv", null)]
    [TestCase("Моана.mp4", null)]
    public void Year_IsTakenFromTheFileName(string fileName, int? year) => Assert.That(FilmTitle.GetYear(fileName), Is.EqualTo(year));

    [Test]
    public void DecomposedLetters_AreJoined() => Assert.That(FilmTitle.Parse("Самоле\u0308ты.mp4"), Is.EqualTo(new[] { "Самолёты" }));

    [TestCase("Самолёты", "самолеты")]
    [TestCase("Человек из стали (2013)", "Человек из стали")]
    [TestCase("Harry Potter & the Order", "harry potter the order")]
    public void Keys_IgnoreDetails(string first, string second) => Assert.That(FilmTitle.GetKey(first), Is.EqualTo(FilmTitle.GetKey(second)));

    [Test]
    public void Films_AreMatchedWithAList_ByAnyTitle()
    {
        string[][] films = [["RIO"], ["Alien vs Predator"], ["Чужой"], ["Неизвестный фильм"]];
        string[][] items = [["Чужой против Хищника", "Alien vs. Predator"], ["Чужой", "Alien"], ["Олдбой", "Oldboy"], ["РИО (2011)", "Rio"]];

        Assert.That(FilmTitle.Match(films, items), Is.EqualTo(new[] { 3, 0, 1, -1 }));
    }
}

/// <summary>
/// Checks selection of moments.
/// </summary>
internal sealed class FramePositionsTests
{
    private static readonly TimeSpan Film = TimeSpan.FromMinutes(100);

    private static double[] GetMinutes(IEnumerable<TimeSpan> positions) => [.. positions.Select(position => Math.Round(position.TotalMinutes, 2))];

    [Test]
    public void Range_SkipsTitles()
    {
        var range = FrameRange.Create(Film, 3, 8);
        Assert.That((range.Start.TotalMinutes, range.End.TotalMinutes), Is.EqualTo((3.0, 92.0)));

        // The last moment has no picture
        Assert.That(FrameRange.Create(Film, 0, 0).End, Is.LessThan(Film));
    }

    [TestCase(60, 40)]
    [TestCase(100, 100)]
    public void Range_IsNeverEmpty(int start, int end) => Assert.That(FrameRange.Create(Film, start, end).Length, Is.GreaterThan(TimeSpan.FromMinutes(99)));

    [Test]
    public void EvenPositions_AreInTheMiddleOfEqualParts() => Assert.That(
        GetMinutes(FramePositions.Select(new FrameRange(TimeSpan.Zero, TimeSpan.FromMinutes(60)), 6, FrameDistribution.Even, new Random(1))),
        Is.EqualTo(new[] { 5, 15, 25, 35, 45, 55 }));

    [Test]
    public void RepeatedSelection_GivesOtherMoments()
    {
        var range = new FrameRange(TimeSpan.Zero, TimeSpan.FromMinutes(60));
        var attempts = Enumerable.Range(0, 5).Select(attempt => GetMinutes(FramePositions.Select(range, 6, FrameDistribution.Even, new Random(1), attempt))).ToArray();

        foreach (var positions in attempts)
        {
            Assert.That(positions.Zip(positions.Skip(1), (first, second) => second - first), Is.All.EqualTo(10).Within(0.02), "Distances are equal");
            Assert.That(positions[0], Is.InRange(1, 9), "Every part gives one frame");
        }

        // Every selection is noticeably different from all previous ones
        var starts = attempts.Select(positions => positions[0]).Order().ToArray();
        Assert.That(starts.Zip(starts.Skip(1), (first, second) => second - first), Is.All.GreaterThan(1));
    }

    [Test]
    public void RandomPositions_CoverTheWholeFilm()
    {
        var range = FrameRange.Create(Film, 3, 8);
        var positions = FramePositions.Select(range, 6, FrameDistribution.Random, new Random(7));

        Assert.That(positions, Is.Ordered);
        Assert.That(positions, Is.EqualTo(FramePositions.Select(range, 6, FrameDistribution.Random, new Random(7))), "The same seed gives the same moments");
        Assert.That(positions, Is.Not.EqualTo(FramePositions.Select(range, 6, FrameDistribution.Random, new Random(8))));

        for (var i = 0; i < 6; i++)
        {
            Assert.That(positions[i], Is.InRange(range.Start + range.Length * i / 6, range.Start + range.Length * (i + 1) / 6));
        }
    }

    [Test]
    public void Neighbours_AreNear_AndInsideTheRange()
    {
        var range = new FrameRange(TimeSpan.Zero, Film);
        var middle = TimeSpan.FromMinutes(50);

        Assert.That(FramePositions.GetNeighbours(middle, range, 6, 5).Select(position => (position - middle).TotalSeconds), Is.EqualTo(new[] { 4, -4, 8, -8, 12 }));
        Assert.That(FramePositions.GetNeighbours(TimeSpan.Zero, range, 6, 5).Select(position => position.TotalSeconds), Is.EqualTo(new[] { 4, 8, 12 }), "There is nothing before the beginning");

        // Parts of a short video are short too
        var neighbours = FramePositions.GetNeighbours(TimeSpan.FromSeconds(5), new FrameRange(TimeSpan.Zero, TimeSpan.FromSeconds(12)), 6, 5);
        Assert.That(neighbours, Has.All.InRange(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(6)));
    }

    [Test]
    public void AnotherPosition_IsFarFromShownOnes_AndStaysInItsPart()
    {
        var range = new FrameRange(TimeSpan.Zero, Film);
        var used = new List<TimeSpan>();
        var position = TimeSpan.FromMinutes(25);
        var random = new Random(3);

        for (var i = 0; i < 10; i++)
        {
            var another = FramePositions.SelectAnother(position, used, range, 10, random);
            Assert.That(another, Is.InRange(TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(30)));
            Assert.That(used.Append(position).Min(moment => (moment - another).Duration()), Is.GreaterThan(TimeSpan.FromSeconds(10)));
            used.Add(another);
        }
    }
}

/// <summary>
/// Checks processing of pictures.
/// </summary>
internal sealed class FramePictureTests
{
    private static SKBitmap Draw(int width, int height, SKColor background, Action<SKCanvas>? draw = null)
    {
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(background);
        draw?.Invoke(canvas);
        return bitmap;
    }

    /// <summary>
    /// Draws a scene with a few objects.
    /// </summary>
    private static SKBitmap DrawScene(int width, int height, int shift = 0, int barHeight = 0, SKColor? color = null) => Draw(width, height, SKColors.Black, canvas =>
    {
        canvas.ClipRect(new SKRect(0, barHeight, width, height - barHeight));
        canvas.Clear(color ?? SKColors.SteelBlue);
        using var paint = new SKPaint { Color = SKColors.Orange };
        canvas.DrawCircle(width * 0.3f + shift, height * 0.5f, height * 0.25f, paint);
        paint.Color = SKColors.DarkSlateGray;
        canvas.DrawRect(width * 0.6f, height * 0.3f, width * 0.3f, height * 0.6f, paint);
    });

    [Test]
    public void EmptyFrames_AreDetected()
    {
        foreach (var color in new[] { SKColors.Black, SKColors.White, SKColors.DarkBlue, new SKColor(12, 12, 14) })
        {
            using var bitmap = Draw(640, 360, color);
            Assert.That(FrameLook.Create(bitmap).IsBlank, Is.True, color.ToString());
        }

        using var spark = Draw(640, 360, SKColors.Black, canvas => canvas.DrawCircle(300, 200, 12, new SKPaint { Color = SKColors.White }));
        Assert.That(FrameLook.Create(spark).IsBlank, Is.True, "A single light point in the darkness");

        using var scene = DrawScene(640, 360);
        Assert.That(FrameLook.Create(scene).IsBlank, Is.False);

        using var night = DrawScene(640, 360, color: new SKColor(8, 8, 12));
        Assert.That(FrameLook.Create(night).IsBlank, Is.False, "A dark scene with visible objects");
    }

    [Test]
    public void SameScenes_AreSimilar()
    {
        using var first = DrawScene(640, 360);
        using var next = DrawScene(640, 360, 4);
        using var other = DrawScene(640, 360, 200);

        Assert.That(FrameLook.Create(first).IsSimilar(FrameLook.Create(next)), Is.True);
        Assert.That(FrameLook.Create(first).IsSimilar(FrameLook.Create(other)), Is.False);
    }

    /// <summary>
    /// Pictures selected by a real author: all of them are good.
    /// </summary>
    [Test]
    public void AuthorPictures_AreNotEmpty_AndHaveNoBars()
    {
        var path = Path.Combine(TestEnvironment.SampleFolder, "full.siq");

        if (!File.Exists(path))
        {
            Assert.Ignore("The sample package is not available");
        }

        using var package = ZipFile.OpenRead(path);

        foreach (var film in package.Entries.Where(entry => entry.FullName.StartsWith("Images/film", StringComparison.Ordinal)).GroupBy(entry => entry.Name.Split('_')[0]).Where((_, index) => index % 8 == 3))
        {
            var pictures = film.Select(entry =>
            {
                using var stream = entry.Open();
                return SKBitmap.Decode(stream);
            }).ToArray();

            var looks = pictures.Select(FrameLook.Create).ToArray();
            Assert.That(looks, Has.None.Matches<FrameLook>(look => look.IsBlank), film.Key);
            Assert.That(looks.SelectMany((look, index) => looks.Skip(index + 1).Select(look.IsSimilar)), Has.None.True, film.Key);
            Assert.That(BlackBars.Find(pictures), Is.Null, film.Key);

            Array.ForEach(pictures, picture => picture.Dispose());
        }
    }

    [Test]
    public void BlackBars_AreCut()
    {
        using var first = DrawScene(1920, 1080, 0, 138);
        using var second = DrawScene(1920, 1080, 300, 138);
        using var black = Draw(1920, 1080, SKColors.Black);

        var area = BlackBars.Find([first, black, second]);
        Assert.That(area, Is.Not.Null);

        var frame = FrameEncoder.Encode(first, area, new FrameFormat(1920, 85));
        Assert.That((frame.Width, frame.Height), Is.EqualTo((1920, 800)));

        using var result = FrameEncoder.Decode(frame.Data);
        Assert.That(FrameLook.GetBrightness(result.GetPixel(20, 1)), Is.GreaterThan(80), "Nothing is left of the bar");
        Assert.That(FrameLook.GetBrightness(result.GetPixel(20, 798)), Is.GreaterThan(80));
    }

    [Test]
    public void DarkScene_IsNotABar()
    {
        // Only the lower part is dark
        using var scene = Draw(1280, 720, SKColors.Black, canvas => canvas.DrawRect(0, 0, 1280, 400, new SKPaint { Color = SKColors.SteelBlue }));
        using var full = DrawScene(1280, 720);
        using var narrow = DrawScene(1280, 720, 0, 100);

        Assert.That(BlackBars.Find([scene]), Is.Null);
        Assert.That(BlackBars.Find([narrow, full]), Is.Null, "Another frame uses the whole height");
        Assert.That(BlackBars.Find([]), Is.Null);
    }

    [TestCase(3840, 2160, 1920, 1920, 1080)]
    [TestCase(1280, 536, 1920, 1280, 536)]
    [TestCase(1080, 1920, 960, 540, 960)]
    public void Pictures_AreReduced_ButNotEnlarged(int width, int height, int maxSize, int newWidth, int newHeight)
    {
        using var scene = DrawScene(width, height);
        var frame = FrameEncoder.Encode(scene, null, new FrameFormat(maxSize, 85));

        Assert.That((frame.Width, frame.Height), Is.EqualTo((newWidth, newHeight)));
        Assert.That(frame.Data[..3], Is.EqualTo(new byte[] { 0xFF, 0xD8, 0xFF }), "JPEG");
    }

    [Test]
    public void BigFiles_AreCompressedStronger()
    {
        // Noise cannot be compressed well
        using var noise = new SKBitmap(1920, 1080);
        new Random(1).NextBytes(noise.GetPixelSpan());

        var frame = FrameEncoder.Encode(noise, null, new FrameFormat(1920, 95));
        var usual = FrameEncoder.Encode(noise, null, new FrameFormat(1920, 40));

        Assert.That(frame.Data.Length, Is.LessThan(Math.Max(1024 * 1024, usual.Data.Length) + 1));
    }

    [Test]
    public void WrongData_IsReported() => Assert.That(() => FrameEncoder.Decode([1, 2, 3]), Throws.InstanceOf<InvalidDataException>());
}
