using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Input debugger for every SceneObject. Buttons are greyed out when the object has no input surface
/// or no handler for them. Objects with a debug override run only on debug input while Debug Mode is on.
/// Fields marked DebugField are drawn after every other field.
/// </summary>
[CustomEditor(typeof(SceneObject), true)]
internal sealed class SceneObjectEditor : Editor
{
    private enum AttackDirection
    {
        Left,
        Right,
        Up,
        Down,
    }

    private const double AttackRepeatSeconds = 0.20;

    private bool debugMode;

    private Vector2 manualMovement;
    private bool manualJumpHeld;
    private bool manualAttackLeftHeld;
    private bool manualAttackRightHeld;
    private bool manualAttackUpHeld;
    private bool manualAttackDownHeld;

    private readonly Dictionary<AttackDirection, double> nextAttackAllowedTime = new();


    #region Capabilities

    private IMovementInputEditor MovementInput => target as IMovementInputEditor;
    private IAttackInputEditor AttackInput => target as IAttackInputEditor;
    private IDebugInputOverride DebugOverride => target as IDebugInputOverride;

    /// <summary>Has a movement input surface and a handler that acts on it.</summary>
    private bool CanMove
    {
        get
        {
            SceneObject sceneObject = target as SceneObject;
            return MovementInput != null && sceneObject != null && sceneObject.GetComponent<IMovementAction>() != null;
        }
    }

    /// <summary>Has an attack input surface and a handler that acts on it.</summary>
    private bool CanAttack
    {
        get
        {
            SceneObject sceneObject = target as SceneObject;
            return AttackInput != null && sceneObject != null && sceneObject.GetComponent<IAttack>() != null;
        }
    }

    #endregion


    #region Lifecycle

    private void OnEnable()
    {
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private void OnDisable()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;

        if (Application.isPlaying)
        {
            ResetInputs();
            ReleaseDebugOverride();
        }
    }

    private void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode || change == PlayModeStateChange.EnteredEditMode)
            ResetInputs();
    }

    #endregion


    #region Inspector

    public override void OnInspectorGUI()
    {
        DrawFields();

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Input Debugger", EditorStyles.boldLabel);

        bool newDebugMode = EditorGUILayout.Toggle("Debug Mode", debugMode);
        if (newDebugMode != debugMode)
        {
            debugMode = newDebugMode;

            if (!debugMode)
            {
                ResetInputs();
                ReleaseDebugOverride();
            }
        }

        if (!debugMode)
            return;

        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Enter Play Mode to use Input Debugger", MessageType.Error);
            return;
        }

        if (!CanMove && !CanAttack)
            EditorGUILayout.HelpBox("This object takes no debug input.", MessageType.Info);

        DrawControls();
    }

    /// <summary>Draws every serialized field, with fields marked DebugField last.</summary>
    private void DrawFields()
    {
        serializedObject.Update();

        List<SerializedProperty> debugProperties = new();
        SerializedProperty property = serializedObject.GetIterator();
        bool enterChildren = true;

        while (property.NextVisible(enterChildren))
        {
            enterChildren = false;

            if (IsDebugField(property.name))
            {
                debugProperties.Add(property.Copy());
                continue;
            }

            using (new EditorGUI.DisabledScope(property.propertyPath == "m_Script"))
                EditorGUILayout.PropertyField(property, true);
        }

        foreach (SerializedProperty debugProperty in debugProperties)
            EditorGUILayout.PropertyField(debugProperty, true);

        serializedObject.ApplyModifiedProperties();
    }

    /// <summary>Whether the target's field with this name, declared on its type or any base type, is marked DebugField.</summary>
    private bool IsDebugField(string fieldName)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        for (Type type = target.GetType(); type != null; type = type.BaseType)
        {
            FieldInfo field = type.GetField(fieldName, flags);

            if (field != null)
                return field.IsDefined(typeof(DebugFieldAttribute), true);
        }

        return false;
    }

    private void DrawControls()
    {
        EditorGUILayout.Space(6);

        using (new EditorGUI.DisabledScope(!CanMove))
        {
            EditorGUILayout.BeginHorizontal();
            bool moveLeftHeld = GUILayout.RepeatButton("Move Left");
            bool moveRightHeld = GUILayout.RepeatButton("Move Right");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            bool moveUpHeld = GUILayout.RepeatButton("Move Up");
            bool moveDownHeld = GUILayout.RepeatButton("Move Down");
            EditorGUILayout.EndHorizontal();

            Vector2 desiredMovement = Vector2.zero;
            if (moveLeftHeld && !moveRightHeld)
                desiredMovement.x = -1f;
            else if (moveRightHeld && !moveLeftHeld)
                desiredMovement.x = 1f;

            if (moveUpHeld && !moveDownHeld)
                desiredMovement.y = 1f;
            else if (moveDownHeld && !moveUpHeld)
                desiredMovement.y = -1f;

            manualMovement = desiredMovement;

            manualJumpHeld = GUILayout.RepeatButton("Jump");
        }

        EditorGUILayout.Space(4);

        using (new EditorGUI.DisabledScope(!CanAttack))
        {
            EditorGUILayout.BeginHorizontal();
            manualAttackLeftHeld = GUILayout.RepeatButton("Attack Left");
            manualAttackRightHeld = GUILayout.RepeatButton("Attack Right");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            manualAttackUpHeld = GUILayout.RepeatButton("Attack Up");
            manualAttackDownHeld = GUILayout.RepeatButton("Attack Down");
            EditorGUILayout.EndHorizontal();
        }
    }

    #endregion


    #region Input

    private void ResetInputs()
    {
        manualMovement = Vector2.zero;
        manualJumpHeld = false;
        manualAttackLeftHeld = false;
        manualAttackRightHeld = false;
        manualAttackUpHeld = false;
        manualAttackDownHeld = false;

        IMovementInputEditor movement = MovementInput;
        if (movement != null)
        {
            movement.DebugMovementInput(Vector2.zero);
            movement.DebugJumpInput(0f);
        }
    }

    private void ReleaseDebugOverride()
    {
        IDebugInputOverride debugOverride = DebugOverride;
        if (debugOverride != null)
            debugOverride.DebugInputActive = false;
    }

    private void OnEditorUpdate()
    {
        if (!debugMode || !Application.isPlaying || target == null)
            return;

        IDebugInputOverride debugOverride = DebugOverride;
        if (debugOverride != null)
            debugOverride.DebugInputActive = true;

        if (CanMove)
        {
            IMovementInputEditor movement = MovementInput;
            movement.DebugMovementInput(manualMovement);
            movement.DebugJumpInput(manualJumpHeld ? 1f : 0f);
        }

        if (CanAttack)
        {
            IAttackInputEditor attack = AttackInput;

            if (manualAttackLeftHeld)
                TryFireAttack(attack, AttackDirection.Left);
            if (manualAttackRightHeld)
                TryFireAttack(attack, AttackDirection.Right);
            if (manualAttackUpHeld)
                TryFireAttack(attack, AttackDirection.Up);
            if (manualAttackDownHeld)
                TryFireAttack(attack, AttackDirection.Down);
        }

        Repaint();
    }

    /// <summary>Buffers an attack in a direction, at most once per repeat interval per direction.</summary>
    private void TryFireAttack(IAttackInputEditor attack, AttackDirection direction)
    {
        double now = Time.time;

        if (nextAttackAllowedTime.TryGetValue(direction, out double nextAllowed) && now < nextAllowed)
            return;

        switch (direction)
        {
            case AttackDirection.Left:
                attack.DebugAttackInput(Vector2.left);
                break;
            case AttackDirection.Right:
                attack.DebugAttackInput(Vector2.right);
                break;
            case AttackDirection.Up:
                attack.DebugAttackInput(Vector2.up);
                break;
            case AttackDirection.Down:
                attack.DebugAttackInput(Vector2.down);
                break;
        }

        nextAttackAllowedTime[direction] = now + AttackRepeatSeconds;
    }

    #endregion
}
