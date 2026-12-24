using System;

namespace RightDock.Modules
{
    /// <summary>
    /// A module view that has something worth saying in large type in its panel header,
    /// such as "3 to do today".
    /// </summary>
    internal interface IPanelHeadline
    {
        string Headline { get; }

        string HeadlineDetail { get; }

        event Action HeadlineChanged;
    }
}
