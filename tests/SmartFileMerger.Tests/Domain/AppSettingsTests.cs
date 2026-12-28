namespace SmartFileMerger.Tests.Domain;

using FluentAssertions;
using SmartFileMerger.Domain.Models;
using Xunit;

public sealed class AppSettingsTests
{
    [Fact]
    public void Empty_WhenAccessed_ReturnsSettingsWithoutDirectories()
    {
        var empty = AppSettings.Empty;

        empty.LastSourceDirectory.Should().BeNull();
        empty.LastTargetDirectory.Should().BeNull();
    }

    [Fact]
    public void GetSuggestedSource_WhenSourceIsNull_ReturnsNull()
    {
        var settings = AppSettings.Empty;

        var suggested = settings.GetSuggestedSource(_ => true);

        suggested.Should().BeNull();
    }

    [Fact]
    public void GetSuggestedSource_WhenSourceExists_ReturnsSource()
    {
        var source = new DirectoryRoot(@"C:\Source");
        var settings = new AppSettings(LastSourceDirectory: source);

        var suggested = settings.GetSuggestedSource(dir => dir == source);

        suggested.Should().Be(source);
    }

    [Fact]
    public void GetSuggestedSource_WhenSourceDoesNotExist_ReturnsNull()
    {
        var source = new DirectoryRoot(@"Z:\Disconnected");
        var settings = new AppSettings(LastSourceDirectory: source);

        var suggested = settings.GetSuggestedSource(_ => false);

        suggested.Should().BeNull();
    }

    [Fact]
    public void GetSuggestedSource_WhenPredicateIsNull_ThrowsArgumentNullException()
    {
        var settings = AppSettings.Empty;

        var act = () => settings.GetSuggestedSource(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void GetSuggestedTarget_WhenTargetIsNull_ReturnsNull()
    {
        var source = new DirectoryRoot(@"C:\Source");
        var settings = AppSettings.Empty;

        var suggested = settings.GetSuggestedTarget(source, _ => true);

        suggested.Should().BeNull();
    }

    [Fact]
    public void GetSuggestedTarget_WhenTargetExistsAndIsValid_ReturnsTarget()
    {
        var source = new DirectoryRoot(@"C:\Source");
        var target = new DirectoryRoot(@"D:\Target");
        var settings = new AppSettings(LastTargetDirectory: target);

        var suggested = settings.GetSuggestedTarget(source, dir => dir == target);

        suggested.Should().Be(target);
    }

    [Fact]
    public void GetSuggestedTarget_WhenTargetDoesNotExist_ReturnsNull()
    {
        var source = new DirectoryRoot(@"C:\Source");
        var target = new DirectoryRoot(@"Z:\OfflineTarget");
        var settings = new AppSettings(LastTargetDirectory: target);

        var suggested = settings.GetSuggestedTarget(source, _ => false);

        suggested.Should().BeNull();
    }

    [Fact]
    public void GetSuggestedTarget_WhenTargetMatchesSourceCaseInsensitively_ReturnsNull()
    {
        var selectedSource = new DirectoryRoot(@"C:\Source");
        var savedTarget = new DirectoryRoot(@"c:\source");
        var settings = new AppSettings(LastTargetDirectory: savedTarget);

        var suggested = settings.GetSuggestedTarget(selectedSource, _ => true);

        suggested.Should().BeNull();
    }

    [Fact]
    public void GetSuggestedTarget_WhenTargetIsSubdirectoryOfSource_ReturnsNull()
    {
        var selectedSource = new DirectoryRoot(@"C:\Source");
        var savedTarget = new DirectoryRoot(@"C:\Source\Archive");
        var settings = new AppSettings(LastTargetDirectory: savedTarget);

        var suggested = settings.GetSuggestedTarget(selectedSource, _ => true);

        suggested.Should().BeNull();
    }

    [Fact]
    public void GetSuggestedTarget_WhenTargetIsParentOfSourceAndExists_ReturnsTarget()
    {
        var selectedSource = new DirectoryRoot(@"C:\Data\Incoming");
        var savedTarget = new DirectoryRoot(@"C:\Data");
        var settings = new AppSettings(LastTargetDirectory: savedTarget);

        var suggested = settings.GetSuggestedTarget(selectedSource, _ => true);

        suggested.Should().Be(savedTarget);
    }

    [Fact]
    public void GetSuggestedTarget_WhenArgumentsAreNull_ThrowsArgumentNullException()
    {
        var source = new DirectoryRoot(@"C:\Source");
        var settings = AppSettings.Empty;

        var actSource = () => settings.GetSuggestedTarget(null!, _ => true);
        var actPredicate = () => settings.GetSuggestedTarget(source, null!);

        actSource.Should().Throw<ArgumentNullException>();
        actPredicate.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void WithDirectories_WhenPairIsValid_ReturnsUpdatedSettingsRecord()
    {
        var source = new DirectoryRoot(@"C:\Source");
        var target = new DirectoryRoot(@"D:\Target");

        var updated = AppSettings.Empty.WithDirectories(source, target);

        updated.LastSourceDirectory.Should().Be(source);
        updated.LastTargetDirectory.Should().Be(target);
        AppSettings.Empty.LastSourceDirectory.Should().BeNull();
    }

    [Fact]
    public void WithDirectories_WhenDirectoriesAreIdentical_ThrowsArgumentException()
    {
        var source = new DirectoryRoot(@"C:\Same");
        var target = new DirectoryRoot(@"c:\same");

        var act = () => AppSettings.Empty.WithDirectories(source, target);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithDirectories_WhenTargetIsSubdirectoryOfSource_ThrowsArgumentException()
    {
        var source = new DirectoryRoot(@"C:\Data");
        var target = new DirectoryRoot(@"C:\Data\SubFolder");

        var act = () => AppSettings.Empty.WithDirectories(source, target);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void WithDirectories_WhenArgumentsAreNull_ThrowsArgumentNullException()
    {
        var valid = new DirectoryRoot(@"C:\Valid");

        var actSource = () => AppSettings.Empty.WithDirectories(null!, valid);
        var actTarget = () => AppSettings.Empty.WithDirectories(valid, null!);

        actSource.Should().Throw<ArgumentNullException>();
        actTarget.Should().Throw<ArgumentNullException>();
    }
}
