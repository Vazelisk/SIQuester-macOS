using NUnit.Framework;
using SIQuester.Mac.Services.Spelling;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Declarations of native functions of macOS. A wrong declaration terminates the application, and only on a Mac.
/// </summary>
/// <remarks>
/// Tables are written by hand from the primary sources, constants of the application are not used here:
/// <list type="bullet">
/// <item>NSSpellChecker: https://github.com/phracker/MacOSX-SDKs/blob/master/MacOSX11.3.sdk/System/Library/Frameworks/AppKit.framework/Versions/C/Headers/NSSpellChecker.h</item>
/// <item>The same in .NET for macOS: https://github.com/dotnet/macios/blob/main/src/appkit.cs (interface NSSpellChecker)</item>
/// <item>NSString, NSArray, NSRange, NSOperation: https://github.com/phracker/MacOSX-SDKs/tree/master/MacOSX11.3.sdk/System/Library/Frameworks/Foundation.framework/Versions/C/Headers</item>
/// <item>NSObject, BOOL, objc_getClass, sel_registerName: https://github.com/phracker/MacOSX-SDKs/tree/master/MacOSX11.3.sdk/usr/include/objc</item>
/// <item>objc_autoreleasePoolPush, objc_autoreleasePoolPop: https://github.com/apple-oss-distributions/objc4/blob/main/runtime/objc-internal.h</item>
/// </list>
/// </remarks>
internal sealed class SpellingInteropTests
{
    private const string Library = "/usr/lib/libobjc.A.dylib";

    /// <summary>
    /// Pointers: id, SEL, Class, const char *, const unichar *, NSInteger *.
    /// </summary>
    private const int Pointer = 8;

    /// <summary>
    /// NSInteger and NSUInteger: "typedef long NSInteger; typedef unsigned long NSUInteger".
    /// </summary>
    private const int Integer = 8;

    /// <summary>
    /// "typedef signed char BOOL" for macOS in objc.h, "bool" on Apple Silicon: one byte in both cases.
    /// </summary>
    private const int Bool = 1;

    /// <summary>
    /// "typedef struct _NSRange { NSUInteger location; NSUInteger length; } NSRange".
    /// </summary>
    private const int Range = 16;

    private const int Void = 0;

    /// <summary>
    /// Messages: class, is it a class method, selector, size of the result, sizes of arguments.
    /// </summary>
    private static readonly (string Type, bool IsStatic, string Selector, int Result, int[] Arguments)[] Messages =
    [
        // @property (class, readonly, strong) NSSpellChecker *sharedSpellChecker;
        ("NSSpellChecker", true, "sharedSpellChecker", Pointer, []),

        // @property (class, readonly) BOOL sharedSpellCheckerExists;
        ("NSSpellChecker", true, "sharedSpellCheckerExists", Bool, []),

        // + (NSInteger)uniqueSpellDocumentTag;
        ("NSSpellChecker", true, "uniqueSpellDocumentTag", Integer, []),

        // @property (readonly, copy) NSArray<NSString *> *availableLanguages API_AVAILABLE(macos(10.5));
        ("NSSpellChecker", false, "availableLanguages", Pointer, []),

        // - (NSRange)checkSpellingOfString:(NSString *)stringToCheck startingAt:(NSInteger)startingOffset language:(nullable NSString *)language wrap:(BOOL)wrapFlag
        //   inSpellDocumentWithTag:(NSInteger)tag wordCount:(nullable NSInteger *)wordCount;
        ("NSSpellChecker", false, "checkSpellingOfString:startingAt:language:wrap:inSpellDocumentWithTag:wordCount:", Range, [Pointer, Integer, Pointer, Bool, Integer, Pointer]),

        // - (nullable NSArray<NSString *> *)guessesForWordRange:(NSRange)range inString:(NSString *)string language:(nullable NSString *)language
        //   inSpellDocumentWithTag:(NSInteger)tag API_AVAILABLE(macos(10.6));
        ("NSSpellChecker", false, "guessesForWordRange:inString:language:inSpellDocumentWithTag:", Pointer, [Range, Pointer, Pointer, Integer]),

        // - (void)learnWord:(NSString *)word;
        ("NSSpellChecker", false, "learnWord:", Void, [Pointer]),

        // - (void)ignoreWord:(NSString *)wordToIgnore inSpellDocumentWithTag:(NSInteger)tag;
        ("NSSpellChecker", false, "ignoreWord:inSpellDocumentWithTag:", Void, [Pointer, Integer]),

        // - (void)closeSpellDocumentWithTag:(NSInteger)tag;
        ("NSSpellChecker", false, "closeSpellDocumentWithTag:", Void, [Integer]),

        // + (instancetype)alloc; - (oneway void)release;
        ("NSInvocationOperation", true, "alloc", Pointer, []),
        ("NSInvocationOperation", false, "release", Void, []),

        // - (nullable instancetype)initWithTarget:(id)target selector:(SEL)sel object:(nullable id)arg;
        ("NSInvocationOperation", false, "initWithTarget:selector:object:", Pointer, [Pointer, Pointer, Pointer]),

        // - (void)start;
        ("NSInvocationOperation", false, "start", Void, []),

        // + (instancetype)stringWithCharacters:(const unichar *)characters length:(NSUInteger)length;
        ("NSString", true, "stringWithCharacters:length:", Pointer, [Pointer, Integer]),

        // @property (nullable, readonly) const char *UTF8String NS_RETURNS_INNER_POINTER;
        ("NSString", false, "UTF8String", Pointer, []),

        // @property (readonly) NSUInteger count;
        ("NSArray", false, "count", Integer, []),

        // - (ObjectType)objectAtIndex:(NSUInteger)index;
        ("NSArray", false, "objectAtIndex:", Pointer, [Integer]),

        // - (BOOL)respondsToSelector:(SEL)aSelector; it is sent to classes, which are objects too
        ("NSObject", true, "respondsToSelector:", Bool, [Pointer]),

        // + (BOOL)instancesRespondToSelector:(SEL)aSelector;
        ("NSObject", true, "instancesRespondToSelector:", Bool, [Pointer]),
    ];

    /// <summary>
    /// Functions of the runtime: name, size of the result, sizes of arguments.
    /// </summary>
    private static readonly (string Name, int Result, int[] Arguments)[] Functions =
    [
        // id objc_getClass(const char *name);
        ("objc_getClass", Pointer, [Pointer]),

        // SEL sel_registerName(const char *str);
        ("sel_registerName", Pointer, [Pointer]),

        // void * objc_autoreleasePoolPush(void);
        ("objc_autoreleasePoolPush", Pointer, []),

        // void objc_autoreleasePoolPop(void * context);
        ("objc_autoreleasePoolPop", Void, [Pointer]),
    ];

    private static IEnumerable<MethodInfo> GetMethods() =>
        typeof(SpellCheckerNative).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

    private static int GetSize(Type type) => type == typeof(void) ? Void : type.IsPointer ? Pointer : Marshal.SizeOf(type);

    [Test]
    public void Messages_CorrespondToHeaders()
    {
        var methods = GetMethods().Where(method => method.GetCustomAttribute<MessageAttribute>() != null).ToDictionary(method => method.GetCustomAttribute<MessageAttribute>()!.Selector);
        Assert.That(methods.Keys, Is.EquivalentTo(Messages.Select(message => message.Selector)));

        foreach (var (type, isStatic, selector, result, arguments) in Messages)
        {
            var method = methods[selector];
            var message = method.GetCustomAttribute<MessageAttribute>()!;
            var parameters = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();

            // The attribute exists only if values are passed as is, without any conversion
            var import = method.GetCustomAttribute<DllImportAttribute>();

            Assert.Multiple(() =>
            {
                Assert.That((message.Type, message.IsStatic), Is.EqualTo((type, isStatic)), selector);
                Assert.That((import?.Value, import?.EntryPoint), Is.EqualTo((Library, "objc_msgSend")), selector);
                Assert.That(parameters.Take(2), Is.EqualTo(new[] { typeof(IntPtr), typeof(IntPtr) }), $"{selector}: the receiver and the selector");
                Assert.That(parameters.Skip(2).Select(GetSize), Is.EqualTo(arguments), $"{selector}: arguments");
                Assert.That(GetSize(method.ReturnType), Is.EqualTo(result), $"{selector}: result");
                Assert.That(selector.Count(c => c == ':'), Is.EqualTo(arguments.Length), $"{selector}: every colon means an argument");
            });
        }
    }

    [Test]
    public void Functions_CorrespondToHeaders()
    {
        // Functions with strings have a wrapper, so the real declaration is found inside it
        var imports = GetMethods()
            .Select(method => (Method: method, Import: method.GetCustomAttribute<DllImportAttribute>()))
            .Where(item => item.Import != null && item.Import.EntryPoint != "objc_msgSend")
            .ToDictionary(item => item.Import!.EntryPoint!);

        Assert.That(imports.Keys, Is.EquivalentTo(Functions.Select(function => function.Name)));

        foreach (var (name, result, arguments) in Functions)
        {
            var (method, import) = imports[name];
            Assert.That(import!.Value, Is.EqualTo(Library), name);
            Assert.That(GetSize(method.ReturnType), Is.EqualTo(result), name);
            Assert.That(method.GetParameters().Select(parameter => GetSize(parameter.ParameterType)), Is.EqualTo(arguments), name);
        }
    }

    /// <summary>
    /// Structures up to 16 bytes are returned in registers by both types of processors, so objc_msgSend_stret is not used.
    /// It does not even exist on Apple Silicon: https://github.com/apple-oss-distributions/objc4/blob/main/runtime/message.h
    /// </summary>
    [Test]
    public void Range_ConsistsOfTwoIntegers()
    {
        Assert.That(IntPtr.Size, Is.EqualTo(Pointer), "Only 64-bit systems are supported");
        Assert.That(Marshal.SizeOf<NativeRange>(), Is.EqualTo(Range));
        Assert.That(GetOffset("Location"), Is.Zero);
        Assert.That(GetOffset("Length"), Is.EqualTo(Integer));

        static int GetOffset(string property) => (int)Marshal.OffsetOf<NativeRange>($"<{property}>k__BackingField");
    }

    /// <summary>
    /// An unknown message terminates the application. So all messages which are sent by the engine must be declared: only declared ones are looked up in the system first.
    /// </summary>
    [Test]
    public void AllMessages_AreVerifiedBeforeUse()
    {
        var verified = typeof(SpellCheckerNative).GetMethods(BindingFlags.Static | BindingFlags.Public).Where(method => method.GetCustomAttribute<MessageAttribute>() != null);
        var sent = GetMethods().Where(method => method.IsPublic && method.GetCustomAttribute<DllImportAttribute>()?.EntryPoint == "objc_msgSend");
        Assert.That(sent, Is.EquivalentTo(verified));
        Assert.That(verified.Select(method => method.Name), Is.Unique, "Selectors are found by names of methods");
    }
}
