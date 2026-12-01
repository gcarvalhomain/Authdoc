namespace Authdoc.Application.DTOs;

public class MicrosoftExchangeRequest
{
    // The one-time code from "/sign-in/microsoft#result=<code>".
    public required string Result { get; set; }
}
