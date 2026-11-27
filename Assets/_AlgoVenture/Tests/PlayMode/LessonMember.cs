using System;
using System.Reflection;

namespace AlgoVenture.Tests
{
    // Scene tests drive the same controllers while round state can be exposed by a Core-backed property.
    internal static class LessonMember
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        internal static object Get(object owner, string name) =>
            Find(owner, name) switch
            {
                FieldInfo field => field.GetValue(owner),
                PropertyInfo property => property.GetValue(owner),
                _ => throw new MissingMemberException(owner.GetType().Name, name)
            };

        internal static object GetIfPresent(object owner, string name) =>
            Find(owner, name) == null ? null : Get(owner, name);

        internal static void Set(object owner, string name, object value)
        {
            switch (Find(owner, name))
            {
                case FieldInfo field: field.SetValue(owner, value); break;
                case PropertyInfo property: property.SetValue(owner, value); break;
                default: throw new MissingMemberException(owner.GetType().Name, name);
            }
        }

        internal static bool CanSet(object owner, string name) =>
            Find(owner, name) is FieldInfo or PropertyInfo { CanWrite: true };

        internal static void SetIfPresent(object owner, string name, object value)
        {
            if (Find(owner, name) != null) Set(owner, name, value);
        }

        private static MemberInfo Find(object owner, string name) =>
            (MemberInfo)owner.GetType().GetField(name, Members) ?? owner.GetType().GetProperty(name, Members);
    }
}
