using System;
using System.Collections.Generic;
using Axicultus.Global;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// One window's recently edited items, numbered from 1, as its history menu lists them (Gf.MainHistory,
/// Gf.EditorHistory, Gf.InfoScreenHistory). Kept in the settings section given, one value per position.
/// </summary>
internal sealed class EditHistory(string section)
{
	public const int Capacity = EditHistoryList.Capacity;

	/// <summary>How many items each history keeps (options: MaxEditHistory); the three share it.</summary>
	public static int MaxItems { get; private set; } = 10;

	/// <summary>Counts the changes of MaxItems, so an open editor applies a change once.</summary>
	public static int MaxItemsChanges { get; private set; }

	public static void ChangeMaxItems(int value)
	{
		MaxItems = Math.Min(value, Capacity);
		MaxItemsChanges++;
	}

	public readonly EditHistoryList Items = new();
	public int Count;

	/// <summary>Reads the saved items, keeping those that still exist, each once.</summary>
	public void Load()
	{
		MaxItems = RegUtil.GetRegValue("options", "MaxEditHistory", 10);
		if ((MaxItems < 0) | (MaxItems > Capacity))
		{
			MaxItems = Capacity;
		}
		Count = Capacity;
		for (int i = Capacity; i >= 1; i--)
		{
			Items[i].Id = RegUtil.GetRegValue(section, i.ToString(), "");
			if (Items[i].Id == "")
			{
				Count = i - 1;
			}
		}
		int kept = 0;
		for (int i = 1; i <= Count; i++)
		{
			if (Gf.GetItemTitle(Items[i].Id) != "")
			{
				kept++;
				Items[kept].Id = Items[i].Id;
			}
		}
		Count = kept;
		RemoveDuplicates();
	}

	/// <summary>Writes the first MaxItems items and clears the rest.</summary>
	public void Save()
	{
		RegUtil.SaveRegValue("options", "MaxEditHistory", MaxItems);
		if (Count > MaxItems)
		{
			Count = MaxItems;
		}
		for (int i = 1; i <= Capacity; i++)
		{
			if (i <= Count)
			{
				RegUtil.SaveRegValue(section, i.ToString(), Items[i].Id);
				continue;
			}
			RegUtil.SaveRegValue(section, i.ToString(), "");
			Items[i].Id = "";
		}
	}

	/// <summary>Puts an item first; false, and nothing changes, when it does not exist or is first already.</summary>
	public bool Add(string id)
	{
		if (Gf.GetItemTitle(id) == "" || Items[1].Id == id)
		{
			return false;
		}
		Count = Count < MaxItems ? Count + 1 : MaxItems;
		for (int i = Count; i >= 2; i--)
		{
			Items[i].Id = Items[i - 1].Id;
		}
		Items[1].Id = id;
		RemoveDuplicates();
		return true;
	}

	/// <summary>Fills in the titles, drops the items that no longer exist, and clears the positions after the last.</summary>
	public void Refresh()
	{
		if (Count < 0 || Count > Capacity)
		{
			Count = Capacity;
		}
		int kept = 0;
		for (int i = 1; i <= Count; i++)
		{
			string title = Gf.GetItemTitle(Items[i].Id);
			// Items[0] is always empty, so the first item is compared with nothing.
			if (title != "" && Items[kept].Id != Items[i].Id)
			{
				kept++;
				Items[kept].Id = Items[i].Id;
				Items[kept].Title = title;
			}
		}
		Count = kept;
		for (int i = Count + 1; i <= Capacity; i++)
		{
			Items[i].Id = "";
			Items[i].Title = "";
		}
	}

	private void RemoveDuplicates()
	{
		var unique = new List<(string Id, string Title)>();
		for (int i = 1; i <= Math.Min(Count, Capacity); i++)
		{
			string id = Items[i].Id;
			if (!unique.Exists(item => item.Id == id))
			{
				unique.Add((id, Items[i].Title));
			}
		}
		for (int i = 1; i <= Capacity; i++)
		{
			(Items[i].Id, Items[i].Title) = i <= unique.Count ? unique[i - 1] : ("", "");
		}
		Count = unique.Count;
	}
}
