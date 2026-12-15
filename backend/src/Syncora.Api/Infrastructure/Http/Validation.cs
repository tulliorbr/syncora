using Syncora.Domain;

namespace Syncora.Api.Infrastructure.Http;

/// <summary>Accumulates field errors and throws a 422 at the end (FR-X-001).</summary>
public sealed class Validator
{
    private readonly Dictionary<string, string[]> _errors = [];
    public Dictionary<string, string[]> Errors => _errors;

    public Validator Text(string field, string? value, int min, int max, bool required = true, bool singleLine = true)
    {
        if (value is null)
        {
            if (required) Add(field, "Campo obrigatório.");
            return this;
        }
        var trimmed = value.Trim();
        if (required && trimmed.Length < Math.Max(min, 1)) Add(field, min > 1 ? $"Mínimo de {min} caracteres." : "Campo obrigatório.");
        else if (trimmed.Length < min) Add(field, $"Mínimo de {min} caracteres.");
        if (value.Length > max) Add(field, $"Máximo de {max} caracteres.");
        if (singleLine ? value.Any(char.IsControl) : Domain.Text.HasControlChars(value)) Add(field, "Contém caracteres inválidos.");
        return this;
    }

    public Validator Check(bool condition, string field, string message)
    {
        if (!condition) Add(field, message);
        return this;
    }

    public void Add(string field, string message) =>
        _errors[field] = _errors.TryGetValue(field, out var existing) ? [.. existing, message] : [message];

    public void ThrowIfInvalid()
    {
        if (_errors.Count > 0) throw ApiProblem.Validation(_errors);
    }
}
