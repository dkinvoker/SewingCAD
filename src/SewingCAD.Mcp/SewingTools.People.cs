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
        Ok(PeopleLibrary.Load(session.PeopleFile).People.Select(p => new
        {
            p.Name,
            body = p.Female ? "female" : "male",
            measurements = p.Values.Keys.Order(StringComparer.Ordinal).ToList(),
        }).ToList());

    [McpServerTool(Name = "apply_person")]
    [Description("Puts a saved person's measurements into the current project as a profile and makes it active, so the pattern is drafted and printed for them. Measurements are matched by their standard names; the answer lists those the person has no value for.")]
    public string ApplyPerson([Description("Name from list_people")] string name)
    {
        var library = PeopleLibrary.Load(session.PeopleFile);
        var person = library.Find(name) ?? throw new EditException(library.People.Count == 0
            ? "No people saved yet: the user adds them in SewingCAD under \"My measurements\"."
            : $"No person '{name}'. Known: {string.Join(", ", library.People.Select(p => p.Name))}");
        PersonApplied? applied = null;
        return Mutate(p => applied = PeopleLibrary.Apply(p, person), _ => applied);
    }
}
