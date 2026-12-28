namespace SmartFileMerger.Tests.Infrastructure;

using System.IO;
using FluentAssertions;
using NSubstitute;
using SmartFileMerger.Domain.Interfaces;
using SmartFileMerger.Domain.Models;
using SmartFileMerger.Infrastructure;
using Xunit;

public sealed class JsonAppSettingsServiceTests
{
    private const string ConfigPath = @"C:\Users\Test\AppData\Local\SmartFileMerger\config.json";

    private readonly IFileSystemService _fileSystem;
    private readonly JsonAppSettingsService _sut;

    public JsonAppSettingsServiceTests()
    {
        _fileSystem = Substitute.For<IFileSystemService>();
        _sut = new JsonAppSettingsService(_fileSystem, ConfigPath);
    }

    [Fact]
    public void Constructor_WhenFileSystemIsNull_ThrowsArgumentNullException()
    {
        var act = () => new JsonAppSettingsService(null!, ConfigPath);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Load_WhenConfigFileDoesNotExist_ReturnsEmptySettings()
    {
        _fileSystem.FileExists(ConfigPath).Returns(false);

        var result = _sut.Load();

        result.Should().Be(AppSettings.Empty);
        _fileSystem.DidNotReceive().ReadAllText(Arg.Any<string>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("{invalid json")]
    public void Load_WhenConfigContentIsEmptyNullOrMalformed_ReturnsEmptySettingsWithoutThrowing(string content)
    {
        _fileSystem.FileExists(ConfigPath).Returns(true);
        _fileSystem.ReadAllText(ConfigPath).Returns(content);

        var result = _sut.Load();

        result.Should().Be(AppSettings.Empty);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(NotSupportedException))]
    public void Load_WhenReadAllTextThrowsIoFailure_ReturnsEmptySettingsWithoutThrowing(Type exceptionType)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType, "disk failure")!;
        _fileSystem.FileExists(ConfigPath).Returns(true);
        _fileSystem.ReadAllText(ConfigPath).Returns(_ => throw exception);

        var result = _sut.Load();

        result.Should().Be(AppSettings.Empty);
    }

    [Fact]
    public void Load_WhenFileExistsThrowsIoException_ReturnsEmptySettingsWithoutThrowing()
    {
        _fileSystem.FileExists(ConfigPath).Returns(_ => throw new IOException("access denied"));

        var result = _sut.Load();

        result.Should().Be(AppSettings.Empty);
    }

    [Fact]
    public void Load_WhenOnePathIsMalformedAndOtherIsValid_PreservesValidPathAndDropsMalformed()
    {
        const string json = """
        {
          "lastSourceDirectory": "\u0000bad",
          "lastTargetDirectory": "C:\\Valid"
        }
        """;
        _fileSystem.FileExists(ConfigPath).Returns(true);
        _fileSystem.ReadAllText(ConfigPath).Returns(json);

        var result = _sut.Load();

        result.LastSourceDirectory.Should().BeNull();
        result.LastTargetDirectory.Should().Be(new DirectoryRoot(@"C:\Valid"));
    }

    [Fact]
    public void Load_WhenPathsPointToDisconnectedDriveOrUncShare_LoadsDirectoryRootsCleanly()
    {
        const string json = """
        {
          "lastSourceDirectory": "Z:\\UnpluggedDrive\\Folder",
          "lastTargetDirectory": "\\\\OfflineNas\\Share\\Archive"
        }
        """;
        _fileSystem.FileExists(ConfigPath).Returns(true);
        _fileSystem.ReadAllText(ConfigPath).Returns(json);

        var result = _sut.Load();

        result.LastSourceDirectory.Should().Be(new DirectoryRoot(@"Z:\UnpluggedDrive\Folder"));
        result.LastTargetDirectory.Should().Be(new DirectoryRoot(@"\\OfflineNas\Share\Archive"));
    }

    [Fact]
    public void Load_WhenJsonUsesPascalCasePropertyNames_DeserializesCleanly()
    {
        const string json = """
        {
          "LastSourceDirectory": "C:\\Incoming",
          "LastTargetDirectory": "D:\\Archive"
        }
        """;
        _fileSystem.FileExists(ConfigPath).Returns(true);
        _fileSystem.ReadAllText(ConfigPath).Returns(json);

        var result = _sut.Load();

        result.LastSourceDirectory.Should().Be(new DirectoryRoot(@"C:\Incoming"));
        result.LastTargetDirectory.Should().Be(new DirectoryRoot(@"D:\Archive"));
    }

    [Fact]
    public void Save_ThenLoad_RoundTripsAppSettingsAsIndentedCamelCaseJson()
    {
        string? writtenJson = null;
        _fileSystem.WriteAllText(ConfigPath, Arg.Do<string>(content => writtenJson = content));
        _fileSystem.FileExists(ConfigPath).Returns(_ => writtenJson is not null);
        _fileSystem.ReadAllText(ConfigPath).Returns(_ => writtenJson!);

        var expected = new AppSettings(
            new DirectoryRoot(@"C:\Source"),
            new DirectoryRoot(@"D:\Target"));

        _sut.Save(expected);
        var loaded = _sut.Load();

        writtenJson.Should().NotBeNull();
        writtenJson.Should().Contain("\"lastSourceDirectory\"");
        writtenJson.Should().Contain("\"lastTargetDirectory\"");
        writtenJson.Should().Contain(Environment.NewLine);
        loaded.Should().Be(expected);
    }

    [Fact]
    public void Save_ThenLoad_WhenPathsEndWithApostropheOrWereQuoted_PreservesExactNormalizedPaths()
    {
        string? writtenJson = null;
        _fileSystem.WriteAllText(ConfigPath, Arg.Do<string>(content => writtenJson = content));
        _fileSystem.FileExists(ConfigPath).Returns(_ => writtenJson is not null);
        _fileSystem.ReadAllText(ConfigPath).Returns(_ => writtenJson!);

        var source = new DirectoryRoot(@"C:\Data\Archiv'\");
        var target = new DirectoryRoot("\"D:\\Backup\\Target\"");
        var expected = new AppSettings(source, target);

        _sut.Save(expected);
        var loaded = _sut.Load();

        loaded.LastSourceDirectory.Should().Be(new DirectoryRoot(@"C:\Data\Archiv'"));
        loaded.LastTargetDirectory.Should().Be(new DirectoryRoot(@"D:\Backup\Target"));
        loaded.Should().Be(expected);
    }

    [Fact]
    public void Save_WhenSettingsIsNull_ThrowsArgumentNullException()
    {
        var act = () => _sut.Save(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(NotSupportedException))]
    public void Save_WhenWriteAllTextThrowsIoFailure_SwallowsExceptionGracefully(Type exceptionType)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType, "write failed")!;
        _fileSystem.When(fs => fs.WriteAllText(ConfigPath, Arg.Any<string>()))
                   .Do(_ => throw exception);

        var settings = new AppSettings(new DirectoryRoot(@"C:\Source"), new DirectoryRoot(@"D:\Target"));
        var act = () => _sut.Save(settings);

        act.Should().NotThrow();
    }
}
