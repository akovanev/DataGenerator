using System.Reflection;

namespace Akov.DataGenerator.Utilities;

internal static class NullableTypeChecker
{
    public static bool IsNullableReferenceType(PropertyInfo property)
    {
#if NET6_0_OR_GREATER
        // NullabilityInfoContext is not thread-safe, so a new one is used per call. Results are cached by the callers.
        var nullabilityInfo = new NullabilityInfoContext().Create(property);
        return nullabilityInfo.WriteState == NullabilityState.Nullable
               || (!property.CanWrite && nullabilityInfo.ReadState == NullabilityState.Nullable);
#else
        return true;
#endif
    }
}
