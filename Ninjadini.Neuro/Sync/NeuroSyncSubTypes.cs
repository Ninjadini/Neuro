using System;
using System.Collections.Generic;
using System.Linq;

namespace Ninjadini.Neuro.Sync
{
#if UNITY_6000_5_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class NeuroSyncSubTypes<TRootType>
    {
        static Dictionary<uint, NeuroSyncDelegate<TRootType>> _subClassesByTag;
        internal static Dictionary<Type, uint> _tagBySubClass;
        static NeuroSyncSubDelegate<TRootType> Delegate;
        /// Set on a sub class's table to its root's IsKnownTag - a sub class holds no tag table of its own.
        static Func<uint, bool> _isKnownTagOfRoot;
        
        internal static void RegisterSubClass<TSubClass>(uint tag) where TSubClass : class, TRootType
        {
            if (tag == 0)
            {
                throw new Exception($"Tried to register sub class [{typeof(TSubClass)}] with tag 0");
            }
            RegisterSubClass<TRootType, TSubClass>(tag);
        }

        internal static void RegisterSubClass<TBaseClass, TSubClass>(uint tag) where TSubClass : class, TBaseClass where TBaseClass : TRootType
        {
            if (_subClassesByTag == null)
            {
                _subClassesByTag = new Dictionary<uint, NeuroSyncDelegate<TRootType>>();
                _tagBySubClass = new Dictionary<Type, uint>();
                _tagBySubClass[typeof(TRootType)] = 0;
            }

            if (NeuroSyncTypes<TRootType>.Delegate == null && typeof(TRootType).IsInterface)
            {
                NeuroSyncTypes<TRootType>.SizeType = (uint)FieldSizeType.Child;
                NeuroSyncTypes<TRootType>.Delegate = delegate(INeuroSync neuro, ref TRootType value)
                {
                };
            }
            if (_subClassesByTag.ContainsKey(tag))
            {
                foreach (var kv in _tagBySubClass)
                {
                    if (kv.Value == tag && kv.Key != typeof(TSubClass))
                    {
                        throw new System.Exception($"{typeof(TRootType)}'s subClass tag is already registered for {kv.Key} but we are trying to register again for {typeof(TSubClass)}. {NeuroTagListText.Describe(_tagBySubClass, "tags")}");
                    }
                }
            }
            if (typeof(TBaseClass).IsInterface)
            {
                _subClassesByTag[tag] = delegate(INeuroSync neuro, ref TRootType baseValue)
                {
                    var typedObj = baseValue as TSubClass;
                    NeuroSyncTypes<TSubClass>.GetOrThrow()(neuro, ref typedObj);
                    baseValue = typedObj;
                };
            }
            else
            {
                _subClassesByTag[tag] = delegate(INeuroSync neuro, ref TRootType baseValue)
                {
                    var typedObj = baseValue as TSubClass;
                    NeuroSyncTypes<TSubClass>.GetOrThrow()(neuro, ref typedObj);
                    baseValue = typedObj;
                    neuro.SyncBaseClass<TRootType, TBaseClass>(typedObj);
                };
            }
            _tagBySubClass[typeof(TSubClass)] = tag;
            NeuroSyncSubTypes<TSubClass>._tagBySubClass = _tagBySubClass;
            NeuroSyncSubTypes<TSubClass>._isKnownTagOfRoot ??= IsKnownTag;
            NeuroSyncSubTypes<TSubClass>.Delegate = (INeuroSync neuro, uint tag, ref TSubClass value) =>
            {
                var baseValue = value != null ? (TRootType)value : default;
                GetSubClassDelegateOrThrow(tag)(neuro, ref baseValue);
                if (baseValue is TSubClass typedValue)
                {
                    value = typedValue;
                }
                else if (baseValue is object otherValue)
                {
                    throw NeuroSyncErrors.UnexpectedSubType(typeof(TSubClass), otherValue.GetType());
                }
                else
                {
                    value = null;
                }
            };
        }

        internal static bool Exists()
        {
            return _subClassesByTag != null;
        }
        
        internal static Type[] GetAllSubTypes() // used by NeuroSyncTypes's reflection
        {
            return _tagBySubClass?.Keys.ToArray();
        }
        
        internal static Type GetRootType() // used by NeuroSyncTypes's reflection
        {
            if (_tagBySubClass != null)
            {
                foreach (var kv in _tagBySubClass)
                {
                    if (kv.Value == 0)
                    {
                        return kv.Key;
                    }
                }
            }
            return null;
        }
        
        internal static void Sync(INeuroSync neuro, uint tag, ref TRootType baseValue)
        {
            if (tag == 0)
            {
                NeuroSyncTypes<TRootType>.Delegate(neuro, ref baseValue);
            }
            else if(Delegate != null)
            {
                Delegate(neuro, tag, ref baseValue);
            }
            else
            {
                GetSubClassDelegateOrThrow(tag)(neuro, ref baseValue);
            }
        }

        /// Whether a sub type tag read from data names a class this build has - false for one written by a
        /// build that had a sub class this one has dropped (or not got yet), which readers skip in a collection.
        internal static bool IsKnownTag(uint tag)
        {
            if (tag == 0)
            {
                return true;
            }
            if (_subClassesByTag != null)
            {
                return _subClassesByTag.ContainsKey(tag);
            }
            return _isKnownTagOfRoot != null && _isKnownTagOfRoot(tag);
        }

        static NeuroSyncDelegate<TRootType> GetSubClassDelegateOrThrow(uint tag)
        {
            if (_subClassesByTag == null || !_subClassesByTag.TryGetValue(tag, out var result))
            {
                throw NeuroSyncErrors.UnknownSubTypeTag(typeof(TRootType), tag);
            }
            return result;
        }
        
        internal static NeuroSyncDelegate<TRootType> GetOrThrow(Type type)
        {
            var tag = GetTag(type);
            if (tag == 0)
            {
                return NeuroSyncTypes<TRootType>.Delegate;
            }
            return GetSubClassDelegateOrThrow(tag);
        }
        
        internal static uint GetTag(Type type)
        {
            if (_tagBySubClass == null)
            {
                throw new Exception($"Base type `{typeof(TRootType)}`, requested by `{type}` is not registered.");
            }
            if (!_tagBySubClass.TryGetValue(type, out var result))
            {
                throw new Exception($"Sub type `{type}` of base type `{typeof(TRootType)}` is not registered.");
            }
            return result;
        }
    }
}