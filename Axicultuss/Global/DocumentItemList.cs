using System;
using System.Collections.Generic;
using System.Text;

namespace Axicultus.Global;

public sealed class DocumentItem
{
    public string IdString = "";      // column 0
    public string Type = "";          // column 1
    public string Title = "";         // column 2
    public string IndexGroup = "";    // column 3
    public string NumberAndInfo = ""; // column 4: "<song number>><info>"; passed by ref to ExtractOneInfo
    public string Text;               // a067: "text" of the worship list row's own entry (typed in Axicultus), or null
}

public sealed class DocumentItemList
{
    private readonly List<DocumentItem> items = [new DocumentItem()]; // [0] unused
    public int Count => items.Count - 1;
    public DocumentItem this[int itemNumber]
    {
        get
        {
            while (items.Count <= itemNumber) items.Add(new DocumentItem());
            return items[itemNumber];
        }
    }
    public void Clear() { items.Clear(); items.Add(new DocumentItem()); }
}
