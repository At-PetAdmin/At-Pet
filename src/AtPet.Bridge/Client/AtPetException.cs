namespace AtPet.Bridge.Client;

/// <summary>At-Pet did not take a request. The message is safe to show: it never contains a credential.</summary>
internal sealed class AtPetException(string message, Exception? inner = null) : Exception(message, inner);
