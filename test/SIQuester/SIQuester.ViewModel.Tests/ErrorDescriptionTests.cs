using SIPackages;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Properties;
using System.ClientModel;
using System.Net;
using System.Xml;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks that errors of the system are shown in the language of the interface.
/// </summary>
[TestFixture]
[SetUICulture("ru-RU")]
internal sealed class ErrorDescriptionTests
{
    private string _folder = null!;

    [SetUp]
    public void Setup() => _folder = Directory.CreateTempSubdirectory("errors").FullName;

    private static string Describe(TestDelegate action) => Assert.Catch(action)!.GetDescription();

    [Test]
    public void MissingFileAndFolder()
    {
        var file = Path.Combine(_folder, "пакет.siq");
        Assert.That(Describe(() => File.OpenRead(file)), Is.EqualTo($"Файл не найден: {file}"));

        file = Path.Combine(_folder, "disk", "пакет.siq");
        Assert.That(Describe(() => File.Create(file)), Does.StartWith("Папка не найдена: ").And.Contain("disk"));
    }

    [Test]
    public void InaccessibleFile()
    {
        // A folder cannot be opened as a file
        Assert.That(Describe(() => File.OpenRead(_folder)), Is.EqualTo(string.Format(Resources.ErrorAccessDenied, _folder)));
    }

    [Test]
    public void UsedFile()
    {
        var file = Path.Combine(_folder, "used.siq");
        using var stream = File.Open(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        Assert.That(Describe(() => File.OpenRead(file)), Is.EqualTo($"Файл занят другой программой: {file}"));
    }

    [Test]
    public void DamagedPackage()
    {
        Assert.That(Describe(() => SIDocument.Load(new MemoryStream(new byte[500]))), Is.EqualTo("Файл повреждён или не является пакетом"));
    }

    [Test]
    public void WrongMarkup()
    {
        Assert.That(Describe(() => new XmlDocument().LoadXml("<a>\n<b></a>")), Is.EqualTo("Ошибка разметки: строка 2, позиция 6"));
    }

    [Test]
    public void NoConnection_OfTextGeneration()
    {
        var error = new ClientResultException("No connection could be made", null, new HttpRequestException("No connection could be made"));
        Assert.That(error.GetDescription(), Is.EqualTo("Нет связи с сервером. Проверьте подключение к интернету"));
    }

    [TestCase(HttpStatusCode.NotFound, "Файл удалён или перемещён")]
    [TestCase(HttpStatusCode.Forbidden, "Сайт не разрешает открывать файл из других программ")]
    [TestCase(HttpStatusCode.BadGateway, "Сервер ответил ошибкой 502")]
    public void ServerError(HttpStatusCode status, string expected) =>
        Assert.That(new HttpRequestException("Response status code does not indicate success", null, status).GetDescription(), Is.EqualTo(expected));

    [Test]
    public void UnsupportedArchive() => Assert.That(
        new InvalidDataException("The archive entry was compressed using LZMA and is not supported.").GetDescription(),
        Is.EqualTo("Файл повреждён или не является пакетом"));

    /// <summary>
    /// A flash drive has been taken out or a network folder does not answer. Then its file system does not allow a question mark in the name.
    /// </summary>
    [Test]
    public void ProblemsOfDisks()
    {
        var (noDevice, wrongName) = OperatingSystem.IsWindows() ? (unchecked((int)0x80070015), unchecked((int)0x8007007B)) : (6, 22);
        Assert.That(new IOException("Device not configured : '/Volumes/Flash/a.siq'", noDevice).GetDescription(), Is.EqualTo("Диск не отвечает: он отключён или повреждён"));

        Assert.That(
            new IOException("Invalid argument : '/Volumes/Flash/Что это?.siq'", wrongName).GetDescription(),
            Is.EqualTo("Диск не принимает файл с таким именем: Что это?.siq. Уберите из имени знаки \\ / : * ? \" < > |"));
    }

    [Test]
    public void OtherSystemMessages()
    {
        Assert.That(Describe(() => new BinaryReader(new MemoryStream(1)).ReadInt32()), Is.EqualTo("Файл повреждён или не является пакетом"));
        Assert.That(Describe(() => _ = new Uri("http://")), Is.EqualTo("Неверная ссылка"));
        Assert.That(new TimeoutException().GetDescription(), Is.EqualTo("Сервер не ответил вовремя"));
    }

    [TestCase(401, "OpenAI не принимает ключ. Проверьте его в настройках")]
    [TestCase(429, "Исчерпан лимит запросов OpenAI, или на счёте закончились деньги")]
    [TestCase(500, "Сервер ответил ошибкой 500")]
    public void ErrorOfTextGeneration(int status, string expected)
    {
        var response = NSubstitute.Substitute.For<System.ClientModel.Primitives.PipelineResponse>();
        NSubstitute.SubstituteExtensions.Returns(response.Status, status);
        Assert.That(new ClientResultException($"HTTP {status} (invalid_request_error)", response).GetDescription(), Is.EqualTo(expected));
    }

    [Test]
    public void OwnMessages_AreNotChanged()
    {
        foreach (var error in new Exception[] { new FileNotFoundException("Нет файла"), new InvalidDataException("Нет объекта"), new IOException("Своя ошибка"), new Exception("Другая") })
        {
            Assert.That(error.GetDescription(), Is.EqualTo(error.Message));
            Assert.That(new AggregateException(error).GetDescription(), Is.EqualTo(error.Message));
        }
    }
}
