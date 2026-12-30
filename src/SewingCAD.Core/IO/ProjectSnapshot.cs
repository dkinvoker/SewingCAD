using System.Text;
using SewingCAD.Core.Model;

namespace SewingCAD.Core.IO;

/// <summary>
/// A state of a project to go back to. The pictures are not written into it again: their data never changes, so all
/// states share it and a step costs only the text of the pattern.
/// </summary>
public sealed class ProjectSnapshot : IEquatable<ProjectSnapshot>
{
    private readonly string[] _pictures;

    private ProjectSnapshot(string json, string[] pictures) => (Json, _pictures) = (json, pictures);

    /// <summary>The project without the data of its pictures.</summary>
    public string Json { get; }
    /// <summary>The data of the pictures, in the order of <see cref="Project.Images"/>.</summary>
    public IReadOnlyList<string> Pictures => _pictures;

    public static ProjectSnapshot Take(Project project) =>
        new(ProjectSerializer.Serialize(project.WithoutPictures()), [.. project.Images.Select(i => i.Data)]);

    public Project Restore()
    {
        var project = ProjectSerializer.Deserialize(Json);
        for (var i = 0; i < _pictures.Length; i++) project.Images[i].Data = _pictures[i];
        return project;
    }

    public bool Equals(ProjectSnapshot? other) => other != null && Json == other.Json && _pictures.AsSpan().SequenceEqual(other._pictures);
    public override bool Equals(object? obj) => Equals(obj as ProjectSnapshot);
    public override int GetHashCode() => Json.GetHashCode();

    /// <summary>Lets the pictures of a project read again from its file share the memory of those already there.</summary>
    public static void SharePictures(Project from, Project to)
    {
        foreach (var image in to.Images)
            if (from.FindImage(image.Id) is { } same && same.Data == image.Data) image.Data = same.Data;
    }
}

/// <summary>Undo or redo steps, the newest last. The oldest are dropped when they are too many or take too much memory.</summary>
public sealed class SnapshotStack(int maxSteps = 200, long maxBytes = 128_000_000)
{
    private readonly List<ProjectSnapshot> _steps = [];

    public int Count => _steps.Count;
    public void Clear() => _steps.Clear();

    /// <summary>Memory held by the steps; a picture several of them show counts once.</summary>
    public long Bytes
    {
        get
        {
            var seen = new HashSet<string>(ReferenceEqualityComparer.Instance);
            return sizeof(char) * _steps.Sum(s => s.Json.Length + s.Pictures.Where(seen.Add).Sum(p => (long)p.Length));
        }
    }

    public void Push(ProjectSnapshot step)
    {
        _steps.Add(step);
        if (_steps.Count > maxSteps) _steps.RemoveRange(0, _steps.Count - maxSteps);
        // the last step always stays, however large
        while (_steps.Count > 1 && Bytes > maxBytes) _steps.RemoveRange(0, Math.Max(1, _steps.Count / 10));
    }

    public ProjectSnapshot Pop()
    {
        var last = Peek(1);
        Drop(1);
        return last;
    }

    /// <summary>The state before the last <paramref name="steps"/> edits.</summary>
    public ProjectSnapshot Peek(int steps) => _steps[^steps];
    public void Drop(int steps) => _steps.RemoveRange(_steps.Count - steps, steps);
}
