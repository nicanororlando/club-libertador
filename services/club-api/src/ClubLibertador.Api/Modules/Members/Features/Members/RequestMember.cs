namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>
/// The caller's member as <see cref="MemberResolver"/> loaded it for this request (only <see cref="MembersRepository.AccessFields"/>),
/// so request handlers reuse it instead of reading it again.
/// </summary>
internal sealed class RequestMember
{
    public MemberDocument? Member { get; set; }
}
