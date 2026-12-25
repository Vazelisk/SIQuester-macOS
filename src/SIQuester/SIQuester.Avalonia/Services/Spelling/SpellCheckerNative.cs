using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Describes a message of Objective-C.
/// </summary>
/// <param name="type">Class which receives the message.</param>
/// <param name="selector">Message name. Every colon in it means an argument.</param>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class MessageAttribute(string type, string selector) : Attribute
{
    public string Type { get; } = type;

    public string Selector { get; } = selector;

    /// <summary>
    /// The message is sent to the class itself, not to its instance.
    /// </summary>
    public bool IsStatic { get; init; }
}

/// <summary>
/// Range of a text (NSRange). It is returned in registers on both types of Mac, so <c>objc_msgSend_stret</c> is not necessary.
/// </summary>
/// <param name="Location">Position in UTF-16 characters. NSNotFound when nothing has been found.</param>
/// <param name="Length">Length in UTF-16 characters.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct NativeRange(nuint Location, nuint Length);

/// <summary>
/// Messages of Objective-C classes which are necessary for spell checking.
/// </summary>
/// <remarks>
/// A wrong declaration terminates the application, so every one of them is compared with headers of Apple by SpellingInteropTests.
/// An unknown message terminates it too, so <see cref="GetSelectors" /> asks the system about all of them before the first one is sent.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static unsafe partial class SpellCheckerNative
{
    private const string ObjectiveCLibrary = "/usr/lib/libobjc.A.dylib";
    private const string SendFunction = "objc_msgSend";

    private const string SpellChecker = "NSSpellChecker";
    private const string Operation = "NSInvocationOperation";
    private const string String = "NSString";
    private const string Array = "NSArray";

    #region Runtime

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    public static partial IntPtr GetClass(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetSelector(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial IntPtr PushPool();

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void PopPool(IntPtr pool);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message("NSObject", "respondsToSelector:", IsStatic = true)]
    private static partial byte RespondsToSelector(IntPtr receiver, IntPtr selector, IntPtr message);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message("NSObject", "instancesRespondToSelector:", IsStatic = true)]
    private static partial byte InstancesRespondToSelector(IntPtr receiver, IntPtr selector, IntPtr message);

    /// <summary>
    /// Memory pool. Objects returned by the system live until its end.
    /// </summary>
    public readonly ref struct Pool()
    {
        private readonly IntPtr _pool = PushPool();

        public void Dispose() => PopPool(_pool);
    }

    /// <summary>
    /// Gets selectors of all messages declared here.
    /// </summary>
    /// <returns>Selectors by names of methods.</returns>
    /// <exception cref="PlatformNotSupportedException">The system does not know a class or a message.</exception>
    public static IReadOnlyDictionary<string, IntPtr> GetSelectors()
    {
        var (responds, instancesRespond) = (GetSelector("respondsToSelector:"), GetSelector("instancesRespondToSelector:"));
        var selectors = new Dictionary<string, IntPtr>();

        foreach (var method in typeof(SpellCheckerNative).GetMethods(BindingFlags.Static | BindingFlags.Public))
        {
            if (method.GetCustomAttribute<MessageAttribute>() is not { } message)
            {
                continue;
            }

            var type = GetClass(message.Type);
            var selector = GetSelector(message.Selector);

            if (type == 0 || (message.IsStatic ? RespondsToSelector(type, responds, selector) : InstancesRespondToSelector(type, instancesRespond, selector)) == 0)
            {
                throw new PlatformNotSupportedException($"{message.Type} does not support {message.Selector}");
            }

            selectors[method.Name] = selector;
        }

        return selectors;
    }

    #endregion

    #region Spell checker

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "sharedSpellChecker", IsStatic = true)]
    public static partial IntPtr GetSharedSpellChecker(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "sharedSpellCheckerExists", IsStatic = true)]
    public static partial byte HasSharedSpellChecker(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "uniqueSpellDocumentTag", IsStatic = true)]
    public static partial nint CreateDocumentTag(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "availableLanguages")]
    public static partial IntPtr GetLanguages(IntPtr receiver, IntPtr selector);

    /// <returns>Range of the first unknown word. Its length is zero if there are no such words.</returns>
    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "checkSpellingOfString:startingAt:language:wrap:inSpellDocumentWithTag:wordCount:")]
    public static partial NativeRange CheckSpelling(IntPtr receiver, IntPtr selector, IntPtr text, nint start, IntPtr language, byte wrap, nint documentTag, nint* wordCount);

    /// <returns>Array of strings or null.</returns>
    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "guessesForWordRange:inString:language:inSpellDocumentWithTag:")]
    public static partial IntPtr GetGuesses(IntPtr receiver, IntPtr selector, NativeRange word, IntPtr text, IntPtr language, nint documentTag);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "learnWord:")]
    public static partial void LearnWord(IntPtr receiver, IntPtr selector, IntPtr word);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "ignoreWord:inSpellDocumentWithTag:")]
    public static partial void IgnoreWord(IntPtr receiver, IntPtr selector, IntPtr word, nint documentTag);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(SpellChecker, "closeSpellDocumentWithTag:")]
    public static partial void CloseDocument(IntPtr receiver, IntPtr selector, nint documentTag);

    #endregion

    #region Operation

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(Operation, "alloc", IsStatic = true)]
    public static partial IntPtr AllocateOperation(IntPtr receiver, IntPtr selector);

    /// <returns>The same operation or null if the target does not have this method.</returns>
    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(Operation, "initWithTarget:selector:object:")]
    public static partial IntPtr InitializeOperation(IntPtr receiver, IntPtr selector, IntPtr target, IntPtr method, IntPtr argument);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(Operation, "start")]
    public static partial void StartOperation(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(Operation, "release")]
    public static partial void ReleaseOperation(IntPtr receiver, IntPtr selector);

    #endregion

    #region Strings and arrays

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(String, "stringWithCharacters:length:", IsStatic = true)]
    public static partial IntPtr CreateString(IntPtr receiver, IntPtr selector, char* characters, nuint length);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(String, "UTF8String")]
    public static partial IntPtr GetUtf8(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(Array, "count")]
    public static partial nuint GetCount(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = SendFunction)]
    [Message(Array, "objectAtIndex:")]
    public static partial IntPtr GetItem(IntPtr receiver, IntPtr selector, nuint index);

    #endregion
}
