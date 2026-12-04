using System.Security.Cryptography.X509Certificates;
using SunatBilling.Application.Abstractions;

namespace SunatBilling.Application.Services;

// What a first submission needs besides the commercial draft
internal sealed record NewSubmission(Guid Id, Guid LockId, DateTime Now, Issuer Issuer, X509Certificate2 Certificate);
