using NUnit.Framework;
using SIQuester.Mac.Services.Spelling;
using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Small imitation of the Objective-C runtime and AppKit. It executes code written for macOS on Windows and reports everything what would terminate the application on a Mac:
/// messages to released objects, unknown messages, exceptions of AppKit, extra releases.
/// </summary>
/// <remarks>
/// The application calls functions of a system library, so a real library with the same functions is created: every function just jumps to a method of this class.
/// The method for objc_msgSend is found by the selector: a selector is a pointer to a place where the address of its method is kept.
/// </remarks>
internal sealed unsafe class FakeObjectiveC : IDisposable
{
    private const string Library = "/usr/lib/libobjc.A.dylib";

    private static FakeObjectiveC? _current;
    private static nint _library;

    private readonly Dictionary<string, nint> _classes = [];
    private readonly Dictionary<nint, string> _classNames = [];
    private readonly Dictionary<string, nint> _selectors = [];
    private readonly Dictionary<nint, string> _selectorNames = [];
    private readonly Dictionary<nint, FakeObject> _objects = [];
    private readonly Stack<List<FakeObject>> _pools = [];

    /// <summary>
    /// What would terminate the application.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Sent messages except those of strings and arrays.
    /// </summary>
    public List<string> Messages { get; } = [];

    /// <summary>
    /// Objects which have not been released.
    /// </summary>
    public IEnumerable<FakeObject> Objects => _objects.Values;

    public int PoolCount => _pools.Count;

    /// <summary>
    /// NSApplication.mainMenu.
    /// </summary>
    public FakeMenu? MainMenu { get; set; }

    #region Spell checker

    public string[] Languages { get; set; } = ["en", "en_GB", "de", "ru"];

    /// <summary>
    /// Is the word unknown in the dictionary.
    /// </summary>
    public Func<string, string, bool> IsMisspelled { get; set; } = (word, _) => word is "привтет" or "helllo";

    public string[]? Guesses { get; set; } = ["привет"];

    /// <summary>
    /// The system throws an exception when the spell checker is being created.
    /// </summary>
    public bool IsSpellCheckerBroken { get; set; }

    public FakeObject? SpellChecker { get; private set; }

    /// <summary>
    /// Selectors which the system does not know.
    /// </summary>
    public HashSet<string> UnknownSelectors { get; } = [];

    #endregion

    internal class FakeObject(string type)
    {
        public string Type { get; } = type;

        public nint Handle { get; init; }

        public int RetainCount { get; set; } = 1;

        public string Text { get; set; } = "";

        public FakeObject[] Items { get; set; } = [];

        /// <summary>
        /// Receiver and selector of an operation.
        /// </summary>
        public (nint Receiver, string Selector) Invocation { get; set; }
    }

    internal sealed class FakeMenu() : FakeObject("NSMenu")
    {
        public List<FakeMenuItem> MenuItems { get; } = [];

        public override string ToString() => string.Join(", ", MenuItems.Select(item => item.Text));
    }

    internal sealed class FakeMenuItem() : FakeObject("NSMenuItem")
    {
        public FakeMenu? Menu { get; set; }

        public FakeMenu? Submenu { get; set; }

        public string Action { get; set; } = "";

        public string Key { get; set; } = "";
    }

    #region Library

    public FakeObjectiveC()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            Assert.Ignore("The imitation of the system library is written for Windows");
        }

        if (_library == 0)
        {
            // A loaded library cannot be deleted, so all runs use the same file
            var path = Path.Combine(Path.GetTempPath(), "siquester-tests", "objc1.dll");

            if (!File.Exists(path))
            {
                var newPath = $"{path}.{Environment.ProcessId}";
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(newPath, CreateLibrary(["objc_autoreleasePoolPop", "objc_autoreleasePoolPush", "objc_getClass", "objc_msgSend", "sel_registerName"]));
                File.Move(newPath, path, true);
            }

            if (!NativeLibrary.TryLoad(path, out _library))
            {
                Assert.Ignore("The imitation of the system library cannot be loaded");
            }

            var table = (nint*)NativeLibrary.GetExport(_library, "table");
            table[0] = (nint)(delegate* unmanaged<nint, void>)&PopPool;
            table[1] = (nint)(delegate* unmanaged<nint>)&PushPool;
            table[2] = (nint)(delegate* unmanaged<byte*, nint>)&GetClass;
            table[4] = (nint)(delegate* unmanaged<byte*, nint>)&RegisterName;

            NativeLibrary.SetDllImportResolver(typeof(App).Assembly, (name, _, _) => name == Library ? _library : 0);
        }

        _current = this;
    }

    public void Dispose() => _current = null;

    /// <summary>
    /// Creates a library whose functions jump to addresses from an exported table. objc_msgSend jumps to the address kept in its selector.
    /// </summary>
    private static byte[] CreateLibrary(string[] functions)
    {
        const int code = 0x1000, data = 0x2000, exports = 0x3000;
        var image = new byte[0x800];
        var names = functions.Append("table").ToArray();

        // Headers
        Encoding.ASCII.GetBytes("MZ").CopyTo(image, 0);
        Write32(0x3C, 0x80);
        Encoding.ASCII.GetBytes("PE\0\0").CopyTo(image, 0x80);
        Write16(0x84, 0x8664); // x64
        Write16(0x86, 3); // Sections
        Write16(0x94, 240); // Size of the optional header
        Write16(0x96, 0x2023); // Library without relocations
        const int optional = 0x98;
        Write16(optional, 0x20B);
        Write32(optional + 4, 0x200);
        Write32(optional + 8, 0x400);
        Write32(optional + 20, code);
        BinaryPrimitives.WriteInt64LittleEndian(image.AsSpan(optional + 24), 0x7A0000000);
        Write32(optional + 32, 0x1000);
        Write32(optional + 36, 0x200);
        Write16(optional + 40, 6);
        Write16(optional + 48, 6);
        Write32(optional + 56, 0x4000);
        Write32(optional + 60, 0x200);
        Write16(optional + 68, 2);
        Write16(optional + 70, 0x100);

        foreach (var (offset, size) in new[] { (72, 0x100000), (80, 0x1000), (88, 0x100000), (96, 0x1000) })
        {
            Write32(optional + offset, size);
        }

        Write32(optional + 108, 16);
        Write32(optional + 112, exports);
        Write32(optional + 116, 0x200);

        foreach (var (index, name, address, flags) in new[] { (0, ".text", code, 0x60000020), (1, ".data", data, unchecked((int)0xC0000040)), (2, ".edata", exports, 0x40000040) })
        {
            var section = optional + 240 + index * 40;
            Encoding.ASCII.GetBytes(name).CopyTo(image, section);
            Write32(section + 8, 0x200);
            Write32(section + 12, address);
            Write32(section + 16, 0x200);
            Write32(section + 20, 0x200 + index * 0x200);
            Write32(section + 36, flags);
        }

        // Functions
        for (var i = 0; i < functions.Length; i++)
        {
            var offset = 0x200 + i * 8;

            if (functions[i] == "objc_msgSend")
            {
                (image[offset], image[offset + 1]) = (0xFF, 0x22); // jmp [rdx]
            }
            else
            {
                (image[offset], image[offset + 1]) = (0xFF, 0x25); // jmp [table + i * 8]
                Write32(offset + 2, data + i * 8 - (code + i * 8 + 6));
            }
        }

        // Exports
        const int file = 0x600;
        var (addresses, namePointers, ordinals) = (40, 40 + names.Length * 4, 40 + names.Length * 8);
        var text = ordinals + names.Length * 2;
        Write32(file + 12, exports + text);
        Write32(file + 16, 1);
        Write32(file + 20, names.Length);
        Write32(file + 24, names.Length);
        Write32(file + 28, exports + addresses);
        Write32(file + 32, exports + namePointers);
        Write32(file + 36, exports + ordinals);

        for (var i = 0; i < names.Length; i++)
        {
            Write32(file + addresses + i * 4, i < functions.Length ? code + i * 8 : data);
            Write32(file + namePointers + i * 4, exports + text);
            Write16(file + ordinals + i * 2, i);
            text += Encoding.ASCII.GetBytes(names[i], image.AsSpan(file + text)) + 1;
        }

        return image;

        void Write16(int offset, int value) => BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(offset), (ushort)value);
        void Write32(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(offset), value);
    }

    #endregion

    #region Runtime

    [UnmanagedCallersOnly]
    private static nint GetClass(byte* name) => _current!.GetClass(Marshal.PtrToStringUTF8((nint)name)!);

    [UnmanagedCallersOnly]
    private static nint RegisterName(byte* name) => _current!.GetSelector(Marshal.PtrToStringUTF8((nint)name)!);

    [UnmanagedCallersOnly]
    private static nint PushPool()
    {
        _current!._pools.Push([]);
        return _current._pools.Count;
    }

    [UnmanagedCallersOnly]
    private static void PopPool(nint pool)
    {
        if (pool != _current!._pools.Count)
        {
            _current.Errors.Add($"Pool {pool} is closed, but the current one is {_current._pools.Count}");
            return;
        }

        foreach (var item in _current._pools.Pop())
        {
            _current.Release(item);
        }
    }

    private nint GetClass(string name)
    {
        if (!_classes.TryGetValue(name, out var type))
        {
            _classes[name] = type = Allocate();
            _classNames[type] = name;
        }

        return type;
    }

    private nint GetSelector(string name)
    {
        if (!_selectors.TryGetValue(name, out var selector))
        {
            _selectors[name] = selector = Allocate();
            _selectorNames[selector] = name;

            // The number of arguments is the number of colons
            *(nint*)selector = name == "guessesForWordRange:inString:language:inSpellDocumentWithTag:"
                ? (nint)(delegate* unmanaged<nint, nint, NativeRange, nint, nint, nint, nint>)&SendGuesses
                : name.Count(c => c == ':') switch
                {
                    0 => (nint)(delegate* unmanaged<nint, nint, nint>)&Send0,
                    1 => (nint)(delegate* unmanaged<nint, nint, nint, nint>)&Send1,
                    2 => (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&Send2,
                    3 => (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint>)&Send3,
                    _ => 0
                };
        }

        return selector;
    }

    /// <summary>
    /// A structure is returned with a hidden first argument, so the receiver is in the place of the selector: the address of the only such method is kept in every object.
    /// </summary>
    private static nint Allocate()
    {
        var handle = (nint)NativeMemory.AllocZeroed(16);
        *(nint*)handle = (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, byte, nint, nint*, NativeRange>)&SendCheckSpelling;
        return handle;
    }

    private T Create<T>(T item) where T : FakeObject
    {
        _objects[item.Handle] = item;
        return item;
    }

    private FakeObject AutoRelease(FakeObject item)
    {
        if (_pools.Count > 0)
        {
            _pools.Peek().Add(item);
        }
        else
        {
            Errors.Add($"There is no pool for {item.Type}");
        }

        return item;
    }

    private void Release(FakeObject item)
    {
        if (--item.RetainCount > 0)
        {
            return;
        }

        _objects.Remove(item.Handle);

        if (item is FakeMenu menu)
        {
            foreach (var child in menu.MenuItems)
            {
                child.Menu = null;
                Release(child);
            }
        }
        else if (item is FakeMenuItem { Submenu: { } submenu })
        {
            Release(submenu);
        }

        foreach (var child in item.Items)
        {
            Release(child);
        }
    }

    [UnmanagedCallersOnly]
    private static nint Send0(nint receiver, nint selector) => _current!.Send(receiver, selector);

    [UnmanagedCallersOnly]
    private static nint Send1(nint receiver, nint selector, nint a) => _current!.Send(receiver, selector, a);

    [UnmanagedCallersOnly]
    private static nint Send2(nint receiver, nint selector, nint a, nint b) => _current!.Send(receiver, selector, a, b);

    [UnmanagedCallersOnly]
    private static nint Send3(nint receiver, nint selector, nint a, nint b, nint c) => _current!.Send(receiver, selector, a, b, c);

    [UnmanagedCallersOnly]
    private static nint SendGuesses(nint receiver, nint selector, NativeRange range, nint text, nint language, nint tag)
    {
        var word = _current!.Get(text)?.Text ?? "";
        _current.Messages.Add($"guesses {word} {_current.Get(language)?.Text} {tag}");

        if (range != new NativeRange(0, (nuint)word.Length) || _current.Get(receiver)?.Type != "NSSpellChecker")
        {
            _current.Errors.Add($"Wrong range or receiver: {range}");
        }

        return _current.Guesses == null ? 0 : _current.CreateArray(_current.Guesses).Handle;
    }

    [UnmanagedCallersOnly]
    private static NativeRange SendCheckSpelling(nint receiver, nint selector, nint text, nint start, nint language, byte wrap, nint tag, nint* count)
    {
        var word = _current!.Get(text)?.Text ?? "";
        var dictionary = _current.Get(language)?.Text ?? "";
        _current.Messages.Add($"check {word} {dictionary} {tag}");

        if (_current._selectorNames[selector] != "checkSpellingOfString:startingAt:language:wrap:inSpellDocumentWithTag:wordCount:" || (start, wrap, (nint)count) != (0, 0, 0)
            || _current.Get(receiver)?.Type != "NSSpellChecker")
        {
            _current.Errors.Add($"Wrong arguments: {start}, {wrap}, {(nint)count}");
        }

        return _current.IsMisspelled(word, dictionary) ? new NativeRange(0, (nuint)word.Length) : new NativeRange((nuint)nint.MaxValue, 0);
    }

    /// <summary>
    /// Finds the object. A message to a released one is an error, null is allowed.
    /// </summary>
    private FakeObject? Get(nint handle)
    {
        if (handle == 0)
        {
            return null;
        }

        if (!_objects.TryGetValue(handle, out var item))
        {
            Errors.Add($"Released object {handle:x} is used");
        }

        return item;
    }

    public FakeObject CreateString(string text) => AutoRelease(Create(new FakeObject("NSString") { Handle = Allocate(), Text = text }));

    private FakeObject CreateArray(string[] items)
    {
        var strings = items.Select(CreateString).ToArray();
        Array.ForEach(strings, item => item.RetainCount++);
        return AutoRelease(Create(new FakeObject("NSArray") { Handle = Allocate(), Items = strings }));
    }

    public FakeMenu CreateMenu(string title) => Create(new FakeMenu { Handle = Allocate(), Text = title });

    public FakeMenuItem CreateMenuItem(string title) => Create(new FakeMenuItem { Handle = Allocate(), Text = title });

    #endregion

    #region Messages

    private static readonly Dictionary<string, string[]> InstanceMessages = new()
    {
        ["NSObject"] = ["release", "respondsToSelector:"],
        ["NSString"] = ["UTF8String"],
        ["NSArray"] = ["count", "objectAtIndex:"],
        ["NSApplication"] = ["mainMenu", "hide:"],
        ["NSMenu"] = ["initWithTitle:", "addItemWithTitle:action:keyEquivalent:", "addItem:", "removeItem:", "numberOfItems", "indexOfItem:"],
        ["NSMenuItem"] = ["initWithTitle:action:keyEquivalent:", "setSubmenu:", "menu"],
        ["NSInvocationOperation"] = ["initWithTarget:selector:object:", "start"],
        ["NSSpellChecker"] =
        [
            "availableLanguages", "checkSpellingOfString:startingAt:language:wrap:inSpellDocumentWithTag:wordCount:", "guessesForWordRange:inString:language:inSpellDocumentWithTag:",
            "learnWord:", "ignoreWord:inSpellDocumentWithTag:", "closeSpellDocumentWithTag:"
        ],
    };

    private static readonly Dictionary<string, string[]> ClassMessages = new()
    {
        ["NSObject"] = ["alloc", "respondsToSelector:", "instancesRespondToSelector:"],
        ["NSString"] = ["stringWithUTF8String:", "stringWithCharacters:length:"],
        ["NSApplication"] = ["sharedApplication"],
        ["NSSpellChecker"] = ["sharedSpellChecker", "sharedSpellCheckerExists", "uniqueSpellDocumentTag"],
    };

    private bool Responds(Dictionary<string, string[]> messages, string type, string selector) =>
        !UnknownSelectors.Contains(selector) && (messages["NSObject"].Contains(selector) || messages.GetValueOrDefault(type)?.Contains(selector) == true);

    private nint Send(nint receiver, nint selector, nint a = 0, nint b = 0, nint c = 0)
    {
        var message = _selectorNames[selector];

        if (receiver == 0)
        {
            return 0; // Messages to null do nothing
        }

        try
        {
            if (_classNames.TryGetValue(receiver, out var type))
            {
                if (!Responds(ClassMessages, type, message))
                {
                    throw new InvalidOperationException($"+[{type} {message}]: unrecognized selector");
                }

                return SendToClass(type, message, a, b);
            }

            if (Get(receiver) is not { } item)
            {
                return 0;
            }

            if (!Responds(InstanceMessages, item.Type, message))
            {
                throw new InvalidOperationException($"-[{item.Type} {message}]: unrecognized selector");
            }

            return SendToObject(item, message, a, b, c);
        }
        catch (InvalidOperationException exc)
        {
            Errors.Add(exc.Message); // An exception of Objective-C cannot pass through managed code
            return 0;
        }
    }

    private nint SendToClass(string type, string message, nint a, nint b)
    {
        switch (message)
        {
            case "respondsToSelector:":
                return Responds(ClassMessages, type, _selectorNames[a]) ? 1 : 0;

            case "instancesRespondToSelector:":
                return Responds(InstanceMessages, type, _selectorNames[a]) ? 1 : 0;

            case "stringWithUTF8String:":
                return CreateString(Marshal.PtrToStringUTF8(a)!).Handle;

            case "stringWithCharacters:length:":
                return CreateString(new string((char*)a, 0, (int)b)).Handle;

            case "sharedApplication":
                return (_objects.Values.FirstOrDefault(item => item.Type == "NSApplication") ?? Create(new FakeObject("NSApplication") { Handle = Allocate() })).Handle;

            case "sharedSpellChecker":
                if (SpellChecker == null && IsSpellCheckerBroken)
                {
                    throw new InvalidOperationException("The pasteboard is damaged");
                }

                return (SpellChecker ??= Create(new FakeObject("NSSpellChecker") { Handle = Allocate() })).Handle;

            case "sharedSpellCheckerExists":
                return SpellChecker == null ? 0 : 1;

            case "uniqueSpellDocumentTag":
                return 42;

            case "alloc":
                return type switch
                {
                    "NSMenu" => CreateMenu("").Handle,
                    "NSMenuItem" => CreateMenuItem("").Handle,
                    _ => Create(new FakeObject(type) { Handle = Allocate() }).Handle
                };

            default:
                throw new InvalidOperationException(message);
        }
    }

    private nint SendToObject(FakeObject item, string message, nint a, nint b, nint c)
    {
        if (item.Type is not ("NSString" or "NSArray"))
        {
            Messages.Add($"{item.Type} {message}");
        }

        switch (message)
        {
            case "release":
                Release(item);
                return 0;

            case "respondsToSelector:":
                return Responds(InstanceMessages, item.Type, _selectorNames[a]) ? 1 : 0;

            case "UTF8String":
                var buffer = AutoRelease(Create(new FakeObject("NSData") { Handle = Marshal.StringToCoTaskMemUTF8(item.Text) }));
                return buffer.Handle;

            case "count":
                return item.Items.Length;

            case "objectAtIndex:":
                return a >= 0 && a < item.Items.Length ? item.Items[a].Handle : throw new InvalidOperationException("NSRangeException");

            case "mainMenu":
                return MainMenu?.Handle ?? 0;

            case "initWithTitle:":
                item.Text = Get(a)?.Text ?? throw new InvalidOperationException("The title is nil");
                return item.Handle;

            case "initWithTitle:action:keyEquivalent:":
                Initialize((FakeMenuItem)item);
                return item.Handle;

            case "addItemWithTitle:action:keyEquivalent:":
                var newItem = CreateMenuItem("");
                Initialize(newItem);
                AddItem((FakeMenu)item, newItem);
                Release(newItem);
                return newItem.Handle;

            case "addItem:":
                AddItem((FakeMenu)item, Get(a) as FakeMenuItem);
                return 0;

            case "removeItem:":
                RemoveItem((FakeMenu)item, Get(a) as FakeMenuItem);
                return 0;

            case "numberOfItems":
                return ((FakeMenu)item).MenuItems.Count;

            case "indexOfItem:":
                return ((FakeMenu)item).MenuItems.IndexOf((FakeMenuItem)Get(a)!);

            case "setSubmenu:":
                ((FakeMenuItem)item).Submenu = (FakeMenu)Get(a)!;
                ((FakeMenuItem)item).Submenu!.RetainCount++;
                return 0;

            case "menu":
                return ((FakeMenuItem)item).Menu?.Handle ?? 0;

            case "initWithTarget:selector:object:":
                item.Invocation = (a, _selectorNames[b]);
                return item.Handle;

            case "start":
                try
                {
                    SendToClass(_classNames[item.Invocation.Receiver], item.Invocation.Selector, 0, 0);
                }
                catch (InvalidOperationException)
                {
                    // "If an exception was raised during the execution of the method, accessing the result raises that exception again"
                }

                return 0;

            case "availableLanguages":
                return CreateArray(Languages).Handle;

            case "learnWord:":
                Messages.Add($"learn {Get(a)?.Text}");
                return 0;

            case "ignoreWord:inSpellDocumentWithTag:":
                Messages.Add($"ignore {Get(a)?.Text} {b}");
                return 0;

            case "closeSpellDocumentWithTag:":
                Messages.Add($"close {a}");
                return 0;

            default:
                throw new InvalidOperationException(message);
        }

        void Initialize(FakeMenuItem menuItem)
        {
            menuItem.Text = Get(a)?.Text ?? throw new InvalidOperationException("The title is nil");
            menuItem.Action = b == 0 ? "" : _selectorNames[b];
            menuItem.Key = Get(c)?.Text ?? throw new InvalidOperationException("The key equivalent is nil");
        }
    }

    /// <summary>
    /// "Appends an item to the end of the menu. A nil item will raise an exception".
    /// </summary>
    public void AddItem(FakeMenu menu, FakeMenuItem? item)
    {
        if (item == null || item.Menu != null)
        {
            throw new InvalidOperationException("Item to be inserted into menu already is in another menu");
        }

        item.RetainCount++;
        item.Menu = menu;
        menu.MenuItems.Add(item);
    }

    /// <summary>
    /// "If the item is nil, or is not present in the receiver, an exception will be raised".
    /// </summary>
    public void RemoveItem(FakeMenu menu, FakeMenuItem? item)
    {
        if (item == null || !menu.MenuItems.Remove(item))
        {
            throw new InvalidOperationException("Item is not in the menu");
        }

        item.Menu = null;
        Release(item);
    }

    #endregion
}
