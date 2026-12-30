using System.ComponentModel;
using ModelContextProtocol.Server;
using SewingCAD.Core.Editing;
using SewingCAD.Core.IO;

namespace SewingCAD.Mcp;

public sealed partial class SewingTools
{
    [McpServerTool(Name = "list_people", ReadOnly = true)]
    [Description("Lists the people the user saved in SewingCAD (\"My measurements\"): names and which body measurements each one has. The values stay private until apply_person puts them into a project.")]
    public string ListPeople() =>
        Ok(LoadPeople().People.Select(p => new
        {
            p.Name,
            body = p.Female ? "female" : "male",
            measurements = p.Values.Keys.Order(StringComparer.Ordinal).ToList(),
        }).ToList());

    [McpServerTool(Name = "apply_person")]
    [Description("Puts a saved person's measurements into the current project as a profile and makes it active, so the pattern is drafted and printed for them. Measurements are matched by their standard names; the answer lists those the person has no value for (missing) and the project measurements with non-standard names that no person can fill (unmatched). profile is the name used: a size with the person's name is kept, and the profile is then called \"name (person)\".")]
    public string ApplyPerson([Description("Name from list_people")] string name)
    {
        var library = LoadPeople();
        var person = library.Find(name) ?? throw new EditException(library.People.Count == 0
            ? "No people saved yet: the user adds them in SewingCAD under \"My measurements\"."
            : $"No person '{name}'. Known: {string.Join(", ", library.People.Select(p => p.Name))}");
        PersonApplied? applied = null;
        return Mutate(p => applied = PeopleLibrary.Apply(p, person), _ => applied);
    }

    private PeopleLibrary LoadPeople()
    {
        var library = PeopleLibrary.Load(session.PeopleFile);
        if (library.DamagedCopy is { } copy && library.People.Count == 0)
            throw new EditException($"The file with the saved people is damaged and could not be read. A copy was kept: {copy}. Tell the user.");
        if (library.Unreadable is { } problem) throw new EditException($"The file with the saved people cannot be read: {problem.Message} Tell the user, or try again.");
        return library;
    }
}
