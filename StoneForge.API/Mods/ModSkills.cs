namespace StoneForge;

/// <summary>Skills accessed through <see cref="ModContext.Skills"/>. Skills and handlers belong to that
/// context and use the same registry and unload behavior as <see cref="StoneForge.Skills"/>.</summary>
public sealed class ModSkills
{
    private readonly ModContext _context;
    internal ModSkills(ModContext context) => _context = context;

    /// <inheritdoc cref="StoneForge.Skills.Add"/>
    public T Add<T>(T skill) where T : ModSkillBase => StoneForge.Skills.Add(_context, skill);
    /// <inheritdoc cref="StoneForge.Skills.OnUsed"/>
    public IDisposable OnUsed(Action<SkillCast> handler) => StoneForge.Skills.OnUsed(_context, handler);
}
