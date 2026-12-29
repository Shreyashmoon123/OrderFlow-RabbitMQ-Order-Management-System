namespace OrderFlow.Application.Exceptions;

public class OrderValidationException : Exception
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public OrderValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = new Dictionary<string, string[]>(errors);
    }

    public OrderValidationException(string field, string message)
        : this(new Dictionary<string, string[]>
        {
            [field] = [message]
        })
    {
    }
}
