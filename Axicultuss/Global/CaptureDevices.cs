#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Axicultus.Localization;
using Axicultus.Util;
using Axicultus.Wpf.Media;
using DirectShowLib;

namespace Axicultus;

/// <summary>A video capture device as DirectShow lists it: the name the operator sees and the path that stays the same.</summary>
internal readonly record struct CaptureDevice(string Name, string Path);

/// <summary>One format a capture pin offers (frame intervals in 100 ns units; 0 when the driver does not say).</summary>
internal readonly record struct CaptureFormat(int Width, int Height, long MinInterval, long MaxInterval);

/// <summary>
/// The capture devices (a069): listed by name, found by path, never another device in place of a missing one. Holds the
/// camera ownership the app shares with the caption tab (OBS or the app, never both) and the live camera's status line.
/// </summary>
internal static class CaptureDevices
{
	internal const int Slots = 5;

	/// <summary>One local owner of the webcam at a time, and none while OBS owns it (the caption tab's settings set that).</summary>
	internal static CameraOwnership Ownership { get; } = new();

	/// <summary>What the main window's status bar says about the camera; "" when there is nothing to say.</summary>
	internal static string StatusText => _status();

	// (made when it is read: the camera's name may have got its "(n)" since)
	private static Func<string> _status = () => "";

	/// <summary>Whether the camera that should play is not connected (unplugged, or the remembered one is missing).</summary>
	internal static bool Lost { get; private set; }

	/// <summary>Raised on the UI thread when <see cref="StatusText"/> changes.</summary>
	internal static event Action? StatusChanged;

	// The last capture number bound to a device on first use, shown in the status bar for a while after (a069).
	private static string _boundNotice = "";
	private static long _boundAt = long.MinValue / 2;

	/// <summary>"Capture n is now camera X", for 10 s after a number was bound on first use; "" otherwise.</summary>
	internal static string BoundNotice => Environment.TickCount64 - _boundAt < 10_000 ? _boundNotice : "";

	internal static void Report(string text, bool lost) => Report(() => text, lost);

	internal static void Report(Func<string> status, bool lost)
	{
		string text = status();
		// (the caption tab's status first: the camera's release sets it back to idle while this text may be unchanged)
		if (text.Length > 0 && !Ownership.ObsOwnsCamera) Ownership.Status = text;
		bool same = StatusText == text && Lost == lost;
		(_status, Lost) = (status, lost);
		if (same) return;
		StatusChanged?.Invoke();
	}

	/// <summary>The devices connected now, in DirectShow's order.</summary>
	internal static CaptureDevice[] List()
	{
		var devices = DsDevice.GetDevicesOfCat(FilterCategory.VideoInputDevice);
		try { return [.. devices.Where(d => !string.IsNullOrEmpty(d.DevicePath)).Select(d => new CaptureDevice(d.Name ?? "", d.DevicePath))]; }
		finally { foreach (var device in devices) device.Dispose(); }
	}

	/// <summary>The connected device with this path (case-insensitive), or null: never another one.</summary>
	internal static CaptureDevice? Find(IEnumerable<CaptureDevice> present, string? path) =>
		string.IsNullOrEmpty(path) ? null : present.Cast<CaptureDevice?>().FirstOrDefault(d => string.Equals(d!.Value.Path, path, StringComparison.OrdinalIgnoreCase));

	/// <summary>
	/// The connected device's name as the media page and strip write it (a140): Windows gives two cameras of one model the same
	/// name, so those have their place in Windows' list after it, "name (n)". "" when it is not connected.
	/// </summary>
	internal static string DisplayName(IReadOnlyList<CaptureDevice> present, string? path)
	{
		if (Find(present, path) is not { } device) return "";
		int place = present.ToList().IndexOf(device) + 1;
		return device.Name.Length > 0 && present.Count(other => other.Name == device.Name) > 1 ? $"{device.Name} ({place})" : device.Name;
	}

	// The one source of the cameras' names in the texts (a140: page, strip, status line): Windows' list, read when a name is
	// first shown and after a device came or went. Each path keeps its last name after its device went.
	private static CaptureDevice[] _present = [];
	private static bool _presentRead;
	private static readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Who lists the devices for the names (a test gives its own).</summary>
	internal static Func<CaptureDevice[]> Lister { get; set; } = List;

	/// <summary>A device came or went (WM_DEVICECHANGE): the list is read again when a name is next shown.</summary>
	internal static void DevicesChanged() => _presentRead = false;

	/// <summary>The devices as they were listed last. When Windows fails to list them the old list stays until the next change.</summary>
	internal static CaptureDevice[] Present()
	{
		if (_presentRead) return _present;
		_presentRead = true;
		try
		{
			_present = Lister();
			foreach (var camera in _present) _names[camera.Path] = DisplayName(_present, camera.Path);
		}
		catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Listing the cameras: " + ex.Message); }
		return _present;
	}

	/// <summary>The device's name in the texts, also while it is not connected; <paramref name="unknown"/> when it was never listed.</summary>
	internal static string ShownName(string? path, string unknown)
	{
		Present();
		return _names.TryGetValue(path ?? "", out var name) && name != "" ? name : unknown;
	}

	/// <summary>The number in "&lt;&lt;Capture&gt;&gt;n".</summary>
	internal static int SlotOf(string media) => Math.Clamp(DataUtil.StringToInt(DataUtil.Mid(media, "<<Capture>>".Length)), 1, Slots);

	/// <summary>The name of the camera "&lt;&lt;Capture&gt;&gt;n" means: the device bound to that number (nothing is bound here, as ForSlot does).</summary>
	internal static string SlotName(string media)
	{
		int slot = SlotOf(media);
		var bound = Gf.MediaOutput.CaptureSlotPaths;
		return ShownName(SlotDevices(Present(), bound)[slot - 1]?.Path ?? bound[slot - 1], UnknownName(slot));
	}

	/// <summary>What a capture number is called while no name of its device was ever known.</summary>
	internal static string UnknownName(int slot) => UiText.Get("FrmMain", "LiveCamera") + " " + slot;

	/// <summary>
	/// The device each item-format capture number (1-5) means: a number bound to a connected device keeps it; the other numbers
	/// take the connected devices no number is bound to, in order. A number bound to a missing device gets none (null), so the
	/// same list labels the format dialog's choices and resolves a number at play time.
	/// </summary>
	internal static CaptureDevice?[] SlotDevices(IReadOnlyList<CaptureDevice> present, IReadOnlyList<string> bound)
	{
		var result = new CaptureDevice?[Slots];
		var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < Slots; i++)
			if (i < bound.Count && Find(present, bound[i]) is { } device && taken.Add(device.Path)) result[i] = device;
		var free = new Queue<CaptureDevice>(present.Where(d => !taken.Contains(d.Path)));
		for (int i = 0; i < Slots; i++)
			if (result[i] == null && !(i < bound.Count && !string.IsNullOrEmpty(bound[i])) && free.Count > 0) result[i] = free.Dequeue();
		return result;
	}

	/// <summary>
	/// The device an item-format capture number (1-5) plays now (SlotDevices); a number not bound yet is bound to it and saved,
	/// so it stays that device. A number bound to a missing device gives its path, named by the number (it is reported missing).
	/// </summary>
	internal static CaptureDevice ForSlot(int slot)
	{
		slot = Math.Clamp(slot, 1, Slots);
		var bound = Gf.MediaOutput.CaptureSlotPaths;
		if (SlotDevices(List(), bound)[slot - 1] is { } device)
		{
			if (string.IsNullOrEmpty(bound[slot - 1]))
			{
				Gf.MediaOutput.SaveCaptureSlot(slot, device.Path);
				(_boundNotice, _boundAt) = (UiText.Format("FrmMain", "CaptureSlotBound", slot, ShownName(device.Path, device.Name)), Environment.TickCount64);
				StatusChanged?.Invoke();
			}
			return device;
		}
		return new CaptureDevice(UnknownName(slot), bound[slot - 1] ?? "");
	}

	/// <summary>
	/// The live camera's device: the one chosen by name (its path, missing or not). Never chosen yet: the options' old number's
	/// device, which is then remembered; none when that number has no device.
	/// </summary>
	internal static CaptureDevice ForLiveCamera()
	{
		var options = Gf.MediaOutput;
		if (!string.IsNullOrEmpty(options.CamDevicePath)) return new CaptureDevice(options.CamDeviceName, options.CamDevicePath);
		var present = List();
		if (options.CamNumber < 1 || options.CamNumber > present.Length) return new CaptureDevice("", "");
		var device = present[options.CamNumber - 1];
		options.SaveCameraDevice(device.Path, device.Name);
		return device;
	}

	/// <summary>
	/// The format a webcam plays in: the largest 16:9 up to 1080 lines that reaches about 30 frames a second; failing that, the
	/// largest that reaches it; failing that, the largest. Ties keep the driver's order. -1 when none has a size.
	/// </summary>
	internal static int PickFormat(IReadOnlyList<CaptureFormat> formats)
	{
		static bool Fast(CaptureFormat f) => f.MinInterval <= 0 || f.MinInterval <= 416_667; // 24 fps or better (0: not said)
		static bool Wide(CaptureFormat f) => (long)f.Width * 9 == (long)f.Height * 16 && f.Height <= 1080;
		foreach (var fits in new Func<CaptureFormat, bool>[] { f => Wide(f) && Fast(f), Fast, _ => true })
		{
			int best = -1;
			for (int i = 0; i < formats.Count; i++)
			{
				var f = formats[i];
				if (f.Width <= 0 || f.Height <= 0 || !fits(f)) continue;
				if (best < 0 || (long)f.Width * f.Height > (long)formats[best].Width * formats[best].Height) best = i;
			}
			if (best >= 0) return best;
		}
		return -1;
	}

	/// <summary>The frame interval to ask for: 30 frames a second within what the format allows (0: leave the driver's).</summary>
	internal static long FrameInterval(CaptureFormat format)
	{
		const long thirty = 333_333;
		if (format.MinInterval <= 0 && format.MaxInterval <= 0) return 0;
		long low = format.MinInterval > 0 ? format.MinInterval : thirty, high = format.MaxInterval > 0 ? Math.Max(format.MaxInterval, low) : Math.Max(thirty, low);
		return Math.Clamp(thirty, low, high);
	}
}
