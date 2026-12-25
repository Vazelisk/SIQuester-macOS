using SIQuester.ViewModel.Model;

namespace SIQuester.Mac.Views.Workspaces.NewPackage;

/// <summary>
/// Describes a way to start a new package: a set of parameters, a standard template or a template saved by the user.
/// </summary>
public sealed record PackageStart
{
    public required string Title { get; init; }

    public string Description { get; init; } = "";

    /// <summary>
    /// Caption of the group which starts with this item.
    /// </summary>
    public string? Group { get; init; }

    /// <summary>
    /// Template of the wizard view model.
    /// </summary>
    public required PackageTemplate Template { get; init; }

    /// <summary>
    /// Parameters of the package. Null when the package is a copy of a template file or has no structure.
    /// </summary>
    internal PackageLayout? Layout { get; init; }

    /// <summary>
    /// Are the parameters set by the user.
    /// </summary>
    internal bool IsCustom { get; init; }

    /// <summary>
    /// Can such a package be created by the media folder wizard with pictures and answers.
    /// </summary>
    public bool HasWizard { get; init; }

    /// <summary>
    /// Is the package created from parameters.
    /// </summary>
    public bool HasLayout => Layout != null;

    /// <summary>
    /// Is it a template saved by the user.
    /// </summary>
    public bool IsOwn => Template.FileName != null;
}
