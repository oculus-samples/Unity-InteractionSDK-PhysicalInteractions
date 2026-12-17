/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using Oculus.Interaction;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Meta.XR.Interaction.Editor
{
    /// <summary>
    /// Draws setup references that must implement an interface exactly as a serialized field with
    /// <see cref="InterfaceAttribute"/> draws, for values the inspector applies through setup code
    /// instead of writing a field directly.
    /// </summary>
    /// <remarks>
    /// The <see cref="InterfaceAttribute"/> picker writes its choice after the draw has returned, so
    /// <see cref="ApplyPending"/> applies it on the next Layout and <see cref="HasPending"/> keeps the
    /// inspector repainting until then.
    /// </remarks>
    internal sealed class InterfaceReferenceFields : IDisposable
    {
        private sealed class Field
        {
            public readonly InterfaceReferenceProxy Proxy;
            public readonly SerializedObject SerializedObject;
            public readonly string Property;
            public Object Synced;
            public Action<Object> Assign;

            public Field(string property)
            {
                Proxy = ScriptableObject.CreateInstance<InterfaceReferenceProxy>();
                // Not HideAndDontSave: its NotEditable flag would draw the field disabled.
                Proxy.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
                SerializedObject = new SerializedObject(Proxy);
                Property = property;
            }

            public bool IsValid => Proxy != null;

            public bool IsPending => IsValid && Proxy.Get(Property) != Synced;
        }

        private readonly Dictionary<string, Field> _fields = new();

        public bool HasPending => _fields.Values.Any(field => field.IsPending);

        /// <summary>Call during Layout, before any setup that depends on these references is drawn.</summary>
        public void ApplyPending()
        {
            foreach (Field field in _fields.Values.Where(field => field.IsPending).ToArray())
            {
                Object picked = field.Proxy.Get(field.Property);
                Sync(field, picked);
                field.Assign(picked);
            }
        }

        /// <param name="key">Identifies the field across draws; unique per drawn field.</param>
        /// <param name="assign">Applies a new value; null when the user clears the field.</param>
        public void Draw(string key, GUIContent label, Type interfaceType, Object current, Action<Object> assign)
        {
            Field field = GetField(key, InterfaceReferenceProxy.PropertyFor(interfaceType));
            field.Assign = assign;
            field.SerializedObject.Update();
            if (!field.IsPending)
            {
                Sync(field, current);
            }

            SerializedProperty property = field.SerializedObject.FindProperty(field.Property);
            Object before = property.objectReferenceValue;
            EditorGUILayout.PropertyField(property, label);
            Object value = property.objectReferenceValue;
            if (value != before)
            {
                Sync(field, current);
                assign(value);
            }
        }

        public void Dispose()
        {
            foreach (Field field in _fields.Values)
            {
                field.SerializedObject.Dispose();
                Object.DestroyImmediate(field.Proxy);
            }
            _fields.Clear();
        }

        private Field GetField(string key, string property)
        {
            if (_fields.TryGetValue(key, out Field field) && field.IsValid && field.Property == property)
            {
                return field;
            }
            field?.SerializedObject.Dispose();
            field = new Field(property);
            _fields[key] = field;
            return field;
        }

        private static void Sync(Field field, Object value)
        {
            field.SerializedObject.Update();
            SerializedProperty property = field.SerializedObject.FindProperty(field.Property);
            if (property.objectReferenceValue != value)
            {
                // The drawer and picker record their proxy edits; undoing those would read as a new choice.
                Undo.ClearUndo(field.Proxy);
                property.objectReferenceValue = value;
                field.SerializedObject.ApplyModifiedPropertiesWithoutUndo();
            }
            field.Synced = value;
        }
    }
}
