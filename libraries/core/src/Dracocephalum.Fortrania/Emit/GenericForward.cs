namespace Dracocephalum.Fortrania.Emit;

/// <summary>
/// A method to write into the class of a module under a name that stands
/// for several procedures, which passes its arguments on to one of them:
/// what a host calls where it knows the name the module gives them all.
/// </summary>
/// <param name="Name">The name that stands for the procedures, as a method is named.</param>
/// <param name="Target">The method of the procedure it passes on to.</param>
/// <param name="ReturnType">What that method gives, as C# writes the type.</param>
/// <param name="Parameters">The parameters of that method, each as C# declares it.</param>
/// <param name="Arguments">What passes each parameter on.</param>
internal sealed record GenericForward(string Name, string Target, string ReturnType, IReadOnlyList<string> Parameters, IReadOnlyList<string> Arguments)
{
    /// <summary>
    /// Gets the types of the parameters, by which C# tells two methods of
    /// one name apart.
    /// </summary>
    public string Signature => string.Join(", ", Parameters.Select(parameter => parameter[..parameter.LastIndexOf(' ')]));
}
