using Riok.Mapperly.Abstractions;

using DomainSignInRequest = rip.ge.Domain.Security.Models.SignInRequest;
using ApiSignInRequest = rip.ge.Api.Security.Models.Requests.SignInRequest;

namespace rip.ge.Api.Security.Mappers;

[Mapper]
public static partial class SignInRequestMapper
{
    public static partial DomainSignInRequest MapToDomain(this ApiSignInRequest request);
}
