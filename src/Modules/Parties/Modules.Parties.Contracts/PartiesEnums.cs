namespace Trislab.Modules.Parties.Contracts;

/// <summary>A party is a natural person or a legal person (an organization).</summary>
public enum PartyKind
{
    Person = 0,
    Organization = 1,
}

/// <summary>Whether a person agreed to marketing messages. <c>Unknown</c> until someone sets it.</summary>
public enum MarketingStatus
{
    Unknown = 0,
    OptedIn = 1,
    OptedOut = 2,
}
