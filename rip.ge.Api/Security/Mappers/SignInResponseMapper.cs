using rip.ge.Api.Security.Models.Responses;
using rip.ge.Domain.Security.Models;
using Riok.Mapperly.Abstractions;

namespace rip.ge.Api.Security.Mappers;

[Mapper]
public static partial class SignInResponseMapper
{
    public static partial SignInResponse MapToApi(this LoginToken token);
}
