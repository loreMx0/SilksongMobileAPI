using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;

namespace SpeedrunMod;

[Serializable]
public class Settings
{
    private readonly Assembly _asm = Assembly.GetAssembly(typeof(Settings));
    private readonly Dictionary<FieldInfo, Type> _fields = new Dictionary<FieldInfo, Type>();

    public Dictionary<string, bool> EnabledModules { get; set; } = new Dictionary<string, bool>();
    public Dictionary<string, bool> Booleans { get; set; } = new Dictionary<string, bool>();
    public Dictionary<string, float> Floats { get; set; } = new Dictionary<string, float>();
    public Dictionary<string, int> Integers { get; set; } = new Dictionary<string, int>();

    internal static IEnumerable<Type> GetLoadableTypes(Assembly asm)
    {
        if (asm == null) return Enumerable.Empty<Type>();
        try
        {
            return asm.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            if (ex.LoaderExceptions != null)
            {
                foreach (Exception lex in ex.LoaderExceptions)
                {
                    if (lex != null)
                        Modding.Logger.LogError($"[SpeedrunMod:TypeLoad] {lex.Message}");
                }
            }
            return ex.Types != null ? ex.Types.Where(t => t != null) : Enumerable.Empty<Type>();
        }
        catch (Exception ex)
        {
            Modding.Logger.LogError($"[SpeedrunMod:TypeLoad] {ex}");
            return Enumerable.Empty<Type>();
        }
    }

    public Settings()
    {
        foreach (Type type in GetLoadableTypes(_asm))
        {
            foreach (FieldInfo item in from x in type.GetFields()
                where x.GetCustomAttributes(typeof(SerializeToSetting), inherit: false).Length != 0
                select x)
            {
                _fields.Add(item, type);
            }
        }
    }

    [OnSerializing]
    public void OnBeforeSerialize(StreamingContext _)
    {
        foreach (KeyValuePair<FieldInfo, Type> field in _fields)
        {
            FieldInfo key = field.Key;
            Type value = field.Value;
            if (key.FieldType == typeof(bool))
            {
                Booleans[value.Name + ":" + key.Name] = (bool)key.GetValue(null);
            }
            else if (key.FieldType == typeof(float))
            {
                Floats[value.Name + ":" + key.Name] = (float)key.GetValue(null);
            }
            else if (key.FieldType == typeof(int))
            {
                Integers[value.Name + ":" + key.Name] = (int)key.GetValue(null);
            }
        }
    }

    [OnDeserialized]
    public void OnAfterDeserialize(StreamingContext _)
    {
        foreach (KeyValuePair<FieldInfo, Type> field in _fields)
        {
            FieldInfo key = field.Key;
            Type value = field.Value;
            if (key.FieldType == typeof(bool))
            {
                if (Booleans.TryGetValue(value.Name + ":" + key.Name, out var value2))
                {
                    key.SetValue(null, value2);
                }
            }
            else if (key.FieldType == typeof(float))
            {
                if (Floats.TryGetValue(value.Name + ":" + key.Name, out var value3))
                {
                    key.SetValue(null, value3);
                }
            }
            else if (key.FieldType == typeof(int) && Integers.TryGetValue(value.Name + ":" + key.Name, out var value4))
            {
                key.SetValue(null, value4);
            }
        }
    }
}
