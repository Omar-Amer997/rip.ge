using Test.Api.Security.Models.Responses;
using Test.Domain.Security.Models;
using Riok.Mapperly.Abstractions;

namespace Test.Api.Security.Mappers;

[Mapper]
public static partial class SignInResponseMapper
{
    public static partial SignInResponse MapToApi(this LoginToken token);
}
