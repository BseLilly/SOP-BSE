using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class ElementLabelTests
{
    [Fact(DisplayName = "labelSource none when the element is missing")]
    public void Missing_element_is_label_source_none()
    {
        var (element, source) = ElementLabel.From(null);
        Assert.Null(element);
        Assert.Equal(LabelSource.None, source);
    }

    [Fact(DisplayName = "labelSource none when the element has no name")]
    public void Empty_names_keep_the_element_and_use_none()
    {
        var (element, source) = ElementLabel.From(Snapshot(NameCandidates.Empty, "Button", Array.Empty<string?>(), null));
        Assert.Equal(LabelSource.None, source);
        Assert.NotNull(element);
        Assert.Null(element.Name);
        Assert.Equal("Button", element.ControlType);
        Assert.False(element.IsPassword);
    }

    [Fact(DisplayName = "Named element uses uia and keeps a password flag")]
    public void Named_element_is_uia()
    {
        var snapshot = Snapshot(
            new NameCandidates(null, "Save", null, null, null),
            "Button",
            new string?[] { "Toolbar", null, "Journal Entry" },
            immediateParent: null,
            isPassword: false);
        var (element, source) = ElementLabel.From(snapshot);
        Assert.Equal(LabelSource.Uia, source);
        Assert.NotNull(element);
        Assert.Equal("Save", element.Name);
        Assert.Equal(new[] { "Toolbar", "Journal Entry" }, element.ParentChain);
    }

    [Fact(DisplayName = "Parent chain keeps at most four named ancestors")]
    public void Parent_chain_caps_at_four()
    {
        var (element, _) = ElementLabel.From(Snapshot(
            new NameCandidates("Post", null, null, null, null),
            "Button",
            new string?[] { "One", "Two", "Three", "Four", "Five" },
            null));
        Assert.NotNull(element);
        Assert.Equal(new[] { "One", "Two", "Three", "Four" }, element.ParentChain);
    }

    [Fact(DisplayName = "List, tree, and menu items record the parent name")]
    public void Menu_item_records_parent_name_from_fallbacks()
    {
        var parent = new NameCandidates(null, null, null, "File", null);
        var (element, source) = ElementLabel.From(Snapshot(
            new NameCandidates("Save", null, null, null, null),
            "MenuItem",
            new string?[] { null, "Menu bar" },
            parent));
        Assert.Equal(LabelSource.Uia, source);
        Assert.NotNull(element);
        Assert.Equal(new[] { "File", "Menu bar" }, element.ParentChain);
    }

    [Fact]
    public void Password_flag_is_stored_without_a_value_field()
    {
        var (element, source) = ElementLabel.From(Snapshot(
            new NameCandidates("Password", null, null, null, null),
            "Edit",
            Array.Empty<string?>(),
            null,
            isPassword: true));
        Assert.Equal(LabelSource.Uia, source);
        Assert.NotNull(element);
        Assert.True(element.IsPassword);
        Assert.Equal("Password", element.Name);
    }

    private static ElementSnapshot Snapshot(
        NameCandidates names,
        string controlType,
        IReadOnlyList<string?> ancestors,
        NameCandidates? immediateParent,
        bool isPassword = false) =>
        new(
            names,
            controlType,
            "id",
            "Class",
            new Bounds(1, 2, 3, 4),
            isPassword,
            ancestors,
            immediateParent);
}
