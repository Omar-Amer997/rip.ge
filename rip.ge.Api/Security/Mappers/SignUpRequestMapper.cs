using Riok.Mapperly.Abstractions;

using DomainSignUpRequest = rip.ge.Domain.Security.Models.SignUpRequest;
using ApiSignUpRequest = rip.ge.Api.Security.Models.Requests.SignUpRequest;

namespace rip.ge.Api.Security.Mappers;

[Mapper]
public static partial class SignUpRequestMapper
{
    public static partial DomainSignUpRequest MapToDomain(this ApiSignUpRequest request);
}
