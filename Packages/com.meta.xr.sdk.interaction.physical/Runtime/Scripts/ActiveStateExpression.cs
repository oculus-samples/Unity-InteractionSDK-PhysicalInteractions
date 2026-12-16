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

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Meta.XR.Interaction.Input;
using Oculus.Interaction;
using Oculus.Interaction.PoseDetection.Debug;
using UnityEngine;
using IHand = Meta.XR.Interaction.Input.IHand;

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Evaluates a boolean expression over active states, interactor states and hand skeleton availability
    /// using <c>AND</c>, <c>OR</c>, <c>XOR</c>, <c>NOT</c> and parentheses. This lets a condition such as
    /// <c>(A OR B) AND NOT C</c> be authored on a single component instead of chaining together
    /// several <see cref="ActiveStateGroup"/> / <see cref="ActiveStateNot"/> instances.
    /// </summary>
    /// <remarks>
    /// The expression is authored as an ordered list of <see cref="ExpressionToken"/>s in infix form
    /// (operands and operators, drag-and-drop, no name matching). At <see cref="Awake"/> the token list
    /// is compiled once (shunting-yard, operator precedence) into a flat, allocation-free bytecode
    /// program. After <see cref="Awake"/>/<see cref="Start"/> the program never changes;
    /// <see cref="Active"/> executes it in a single tight loop with short-circuit evaluation.
    /// Precedence (highest to lowest): <c>NOT</c> (unary, right-associative) &gt; <c>AND</c> &gt; <c>XOR</c>
    /// &gt; <c>OR</c>; parentheses override. <c>XOR</c> always evaluates both operands (it cannot
    /// short-circuit).
    /// </remarks>
    public class ActiveStateExpression : MonoBehaviour, IActiveState
    {
        /// <summary>
        /// The kind of a single <see cref="ExpressionToken"/> in the authored expression.
        /// </summary>
        public enum TokenType
        {
            [InspectorName("Active State")]
            ActiveState = 0,
            [InspectorName("NOT")]
            Not = 1,
            [InspectorName("AND")]
            And = 2,
            [InspectorName("OR")]
            Or = 3,
            [InspectorName("XOR")]
            Xor = 6,
            [InspectorName("Interactor")]
            Interactor = 7,
            [InspectorName("(")]
            OpenParenthesis = 4,
            [InspectorName(")")]
            CloseParenthesis = 5,
            [InspectorName("Hand")]
            Hand = 8
        }

        /// <summary>
        /// A single token in the infix expression: an active state, interactor or hand operand,
        /// an operator, or a parenthesis.
        /// </summary>
        [Serializable]
        public class ExpressionToken
        {
            [Tooltip("The kind of this token: an operand (ActiveState, Interactor, Hand) or an operator / parenthesis.")]
            [SerializeField]
            private TokenType _type = TokenType.ActiveState;

            [Tooltip("The IActiveState operand. Only used when Type is ActiveState.")]
            [SerializeField, Interface(typeof(IActiveState))]
            private UnityEngine.Object _activeState;

            [Tooltip("The interactor operand. Only used when Type is Interactor.")]
            [SerializeField, Interface(typeof(IInteractorView))]
            private UnityEngine.Object _interactor;

            [Tooltip("The hand whose skeleton availability is tested. Only used when Type is Hand.")]
            [SerializeField, Interface(typeof(IHand))]
            private UnityEngine.Object _hand;

            [Tooltip("The interactor state(s) to test. Only used when Type is Interactor.")]
            [SerializeField]
            private InteractorActiveState.InteractorProperty _interactorProperty;

            /// <summary>
            /// The kind of this token.
            /// </summary>
            public TokenType Type
            {
                get => _type;
                set => _type = value;
            }

            /// <summary>
            /// The operand object. Only meaningful when <see cref="Type"/> is
            /// <see cref="TokenType.ActiveState"/>.
            /// </summary>
            public UnityEngine.Object ActiveState
            {
                get => _activeState;
                set => _activeState = value;
            }

            /// <summary>
            /// The interactor operand object. Only meaningful when <see cref="Type"/> is
            /// <see cref="TokenType.Interactor"/>.
            /// </summary>
            public UnityEngine.Object Interactor
            {
                get => _interactor;
                set => _interactor = value;
            }

            public UnityEngine.Object Hand
            {
                get => _hand;
                set => _hand = value;
            }

            /// <summary>
            /// The interactor state(s) to test. Only meaningful when <see cref="Type"/> is
            /// <see cref="TokenType.Interactor"/>.
            /// </summary>
            public InteractorActiveState.InteractorProperty InteractorProperty
            {
                get => _interactorProperty;
                set => _interactorProperty = value;
            }

            public ExpressionToken() { }

            public ExpressionToken(TokenType type, UnityEngine.Object activeState = null)
            {
                _type = type;
                if (type == TokenType.Hand)
                {
                    _hand = activeState;
                }
                else
                {
                    _activeState = activeState;
                }
            }

            public ExpressionToken(TokenType type, UnityEngine.Object interactor,
                InteractorActiveState.InteractorProperty interactorProperty)
            {
                _type = type;
                _interactor = interactor;
                _interactorProperty = interactorProperty;
            }
        }

        /// <summary>
        /// The ordered list of tokens describing the boolean expression in infix form,
        /// e.g. <c>( A OR B ) AND NOT C</c>.
        /// </summary>
        [Tooltip("The ordered list of tokens describing the boolean expression in infix form, " +
            "e.g. ( A OR B ) AND NOT C.")]
        [SerializeField]
        private List<ExpressionToken> _tokens = new List<ExpressionToken>();

        private Instruction[] _program;
        private int _stackSize;
        private List<IActiveState> _operands;

        /// <summary>
        /// An opcode in the flat bytecode program produced by <see cref="Compile"/> and executed
        /// by <see cref="Active"/> with a single boolean accumulator register plus a small operand
        /// stack used only by the non-short-circuiting <see cref="OpCode.Xor"/>.
        /// </summary>
        private enum OpCode : byte
        {
            /// <summary>Read an operand into the accumulator: <c>acc = operand.Active</c>.</summary>
            PushOperand,
            /// <summary>Negate the accumulator in place: <c>acc = !acc</c>.</summary>
            Not,
            /// <summary>If the accumulator is <c>false</c>, jump to <c>Target</c> (short-circuit AND).</summary>
            JumpIfFalse,
            /// <summary>If the accumulator is <c>true</c>, jump to <c>Target</c> (short-circuit OR).</summary>
            JumpIfTrue,
            /// <summary>Push the accumulator onto the operand stack (saves an XOR left operand).</summary>
            Push,
            /// <summary>Pop the operand stack and XOR it with the accumulator: <c>acc = pop() ^ acc</c>.</summary>
            Xor
        }

        /// <summary>
        /// A single instruction in the flat evaluation program. <see cref="Operand"/> is only set
        /// for <see cref="OpCode.PushOperand"/>; <see cref="Target"/> is only meaningful for the
        /// jump opcodes.
        /// </summary>
        private readonly struct Instruction
        {
            public readonly OpCode Op;
            public readonly int Target;
            public readonly IActiveState Operand;

            private Instruction(OpCode op, int target, IActiveState operand)
            {
                Op = op;
                Target = target;
                Operand = operand;
            }

            public static Instruction PushOperand(IActiveState operand) =>
                new Instruction(OpCode.PushOperand, 0, operand);

            public static Instruction Not() =>
                new Instruction(OpCode.Not, 0, null);

            public static Instruction Jump(OpCode op, int target) =>
                new Instruction(op, target, null);

            public static Instruction Push() =>
                new Instruction(OpCode.Push, 0, null);

            public static Instruction Xor() =>
                new Instruction(OpCode.Xor, 0, null);
        }

        /// <summary>
        /// A node in the transient compile-time AST built by <see cref="Compile"/>. The AST is
        /// walked once by <see cref="Emit"/> to produce the flat <see cref="Instruction"/> program
        /// and then discarded; it is never evaluated at runtime.
        /// </summary>
        private interface INode
        {
        }

        private class OperandNode : INode
        {
            public readonly IActiveState ActiveState;
            public OperandNode(IActiveState activeState) => ActiveState = activeState;
        }

        private class NotNode : INode
        {
            public readonly INode Child;
            public NotNode(INode child) => Child = child;
        }

        private class AndNode : INode
        {
            public readonly INode Left;
            public readonly INode Right;
            public AndNode(INode left, INode right)
            {
                Left = left;
                Right = right;
            }
        }

        private class OrNode : INode
        {
            public readonly INode Left;
            public readonly INode Right;
            public OrNode(INode left, INode right)
            {
                Left = left;
                Right = right;
            }
        }

        private class XorNode : INode
        {
            public readonly INode Left;
            public readonly INode Right;
            public XorNode(INode left, INode right)
            {
                Left = left;
                Right = right;
            }
        }

        /// <summary>
        /// A small stateless adapter that presents an <see cref="IInteractorView"/> plus an
        /// <see cref="InteractorActiveState.InteractorProperty"/> as an <see cref="IActiveState"/>,
        /// delegating to <see cref="InteractorActiveState.Evaluate"/>. Built once at compile time so
        /// interactor operands flow through the existing operand evaluation path with no per-frame
        /// allocations.
        /// </summary>
        private class InteractorOperand : IActiveState
        {
            private readonly IInteractorView _view;
            private readonly InteractorActiveState.InteractorProperty _property;

            public InteractorOperand(IInteractorView view,
                InteractorActiveState.InteractorProperty property)
            {
                _view = view;
                _property = property;
            }

            public bool Active => InteractorActiveState.Evaluate(_view, _property);
        }

        private class HandOperand : IActiveState
        {
            private readonly IHand _hand;

            public HandOperand(IHand hand) => _hand = hand;

            public bool Active => _hand.HasSkeleton();
        }

        protected virtual void Awake()
        {
            Recompile();
        }

        private void Recompile()
        {
            try
            {
                _program = Compile(out _operands);
                _stackSize = ComputeStackSize(_program);
            }
            catch (Exception e)
            {
                _program = null;
                _stackSize = 0;
                _operands = new List<IActiveState>();
                Debug.LogError($"{nameof(ActiveStateExpression)} failed to compile expression: " +
                    $"{e.Message}", this);
            }
        }

        protected virtual void Start()
        {
            this.AssertCollectionItems(_operands, nameof(_operands));
            this.AssertField(_program, nameof(_program));
        }

        /// <summary>
        /// Evaluates the compiled bytecode program with short-circuit evaluation, using a single
        /// boolean accumulator register plus a small operand stack for XOR. Returns <c>false</c>
        /// if the expression failed to compile.
        /// </summary>
        public bool Active
        {
            get
            {
                Instruction[] program = _program;
                if (program == null)
                {
                    return false;
                }

                Span<bool> stack = stackalloc bool[_stackSize];
                int sp = 0;
                bool acc = false;
                for (int i = 0; i < program.Length; i++)
                {
                    Instruction instruction = program[i];
                    switch (instruction.Op)
                    {
                        case OpCode.PushOperand:
                            acc = instruction.Operand.Active;
                            break;
                        case OpCode.Not:
                            acc = !acc;
                            break;
                        case OpCode.JumpIfFalse:
                            if (!acc)
                            {
                                i = instruction.Target - 1;
                            }
                            break;
                        case OpCode.JumpIfTrue:
                            if (acc)
                            {
                                i = instruction.Target - 1;
                            }
                            break;
                        case OpCode.Push:
                            stack[sp++] = acc;
                            break;
                        case OpCode.Xor:
                            acc = stack[--sp] ^ acc;
                            break;
                    }
                }
                return acc;
            }
        }

        /// <summary>
        /// Compiles the infix <see cref="_tokens"/> list into a flat bytecode program. It first
        /// builds a transient AST using the shunting-yard algorithm with the operator precedence
        /// documented on this class, then walks that AST once via <see cref="Emit"/> (with jump
        /// backpatching) to produce the short-circuiting <see cref="Instruction"/> program.
        /// </summary>
        /// <param name="operands">
        /// Receives every operand adapter, in token order, referenced by the compiled program.
        /// The same references are reused by the debug tree so both paths share one adapter per
        /// operand (in particular a single <see cref="InteractorOperand"/> per interactor token).
        /// </param>
        /// <returns>The flat bytecode program evaluated by <see cref="Active"/>.</returns>
        /// <exception cref="InvalidOperationException">
        /// Thrown when the token sequence is malformed (empty expression, mismatched parentheses,
        /// or an operand/operator in the wrong position).
        /// </exception>
        private Instruction[] Compile(out List<IActiveState> operands)
        {
            operands = new List<IActiveState>();

            if (_tokens == null || _tokens.Count == 0)
            {
                throw new InvalidOperationException("Expression is empty.");
            }

            Stack<INode> nodes = new Stack<INode>();
            Stack<TokenType> operators = new Stack<TokenType>();

            // Tracks whether the previous token allows a following operand / unary NOT / '('.
            // True at the start and right after an operator or '('.
            bool expectOperand = true;

            for (int i = 0; i < _tokens.Count; i++)
            {
                ExpressionToken token = _tokens[i];
                if (token == null)
                {
                    throw new InvalidOperationException($"Null token at index {i}.");
                }

                switch (token.Type)
                {
                    case TokenType.ActiveState:
                        if (!expectOperand)
                        {
                            throw new InvalidOperationException(
                                $"Unexpected operand at index {i}; an operator was expected.");
                        }
                        if (!(token.ActiveState is IActiveState activeState))
                        {
                            throw new InvalidOperationException(
                                $"Operand at index {i} is not a valid {nameof(IActiveState)}.");
                        }
                        operands.Add(activeState);
                        nodes.Push(new OperandNode(activeState));
                        expectOperand = false;
                        break;

                    case TokenType.Interactor:
                        if (!expectOperand)
                        {
                            throw new InvalidOperationException(
                                $"Unexpected operand at index {i}; an operator was expected.");
                        }
                        if (!(token.Interactor is IInteractorView view))
                        {
                            throw new InvalidOperationException(
                                $"Operand at index {i} is not a valid {nameof(IInteractorView)}.");
                        }
                        InteractorOperand interactorOperand =
                            new InteractorOperand(view, token.InteractorProperty);
                        operands.Add(interactorOperand);
                        nodes.Push(new OperandNode(interactorOperand));
                        expectOperand = false;
                        break;

                    case TokenType.Hand:
                        if (!expectOperand)
                        {
                            throw new InvalidOperationException(
                                $"Unexpected operand at index {i}; an operator was expected.");
                        }
                        if (!(token.Hand is IHand hand))
                        {
                            throw new InvalidOperationException(
                                $"Operand at index {i} is not a valid {nameof(IHand)}.");
                        }
                        HandOperand handOperand = new HandOperand(hand);
                        operands.Add(handOperand);
                        nodes.Push(new OperandNode(handOperand));
                        expectOperand = false;
                        break;

                    case TokenType.Not:
                        if (!expectOperand)
                        {
                            throw new InvalidOperationException(
                                $"Unexpected NOT at index {i}; an operator was expected.");
                        }
                        // NOT is unary and right-associative: push without popping.
                        operators.Push(TokenType.Not);
                        break;

                    case TokenType.And:
                    case TokenType.Or:
                    case TokenType.Xor:
                        if (expectOperand)
                        {
                            throw new InvalidOperationException(
                                $"Unexpected binary operator at index {i}; an operand was expected.");
                        }
                        while (operators.Count > 0 &&
                            operators.Peek() != TokenType.OpenParenthesis &&
                            Precedence(operators.Peek()) >= Precedence(token.Type))
                        {
                            ApplyOperator(operators.Pop(), nodes);
                        }
                        operators.Push(token.Type);
                        expectOperand = true;
                        break;

                    case TokenType.OpenParenthesis:
                        if (!expectOperand)
                        {
                            throw new InvalidOperationException(
                                $"Unexpected '(' at index {i}; an operator was expected.");
                        }
                        operators.Push(TokenType.OpenParenthesis);
                        break;

                    case TokenType.CloseParenthesis:
                        if (expectOperand)
                        {
                            throw new InvalidOperationException(
                                $"Unexpected ')' at index {i}; an operand was expected.");
                        }
                        while (operators.Count > 0 && operators.Peek() != TokenType.OpenParenthesis)
                        {
                            ApplyOperator(operators.Pop(), nodes);
                        }
                        if (operators.Count == 0)
                        {
                            throw new InvalidOperationException(
                                $"Mismatched ')' at index {i}.");
                        }
                        operators.Pop(); // discard the matching '('
                        expectOperand = false;
                        break;

                    default:
                        throw new InvalidOperationException(
                            $"Unknown token type {token.Type} at index {i}.");
                }
            }

            if (expectOperand)
            {
                throw new InvalidOperationException(
                    "Expression ends with an operator; an operand was expected.");
            }

            while (operators.Count > 0)
            {
                TokenType op = operators.Pop();
                if (op == TokenType.OpenParenthesis)
                {
                    throw new InvalidOperationException("Mismatched '('.");
                }
                ApplyOperator(op, nodes);
            }

            if (nodes.Count != 1)
            {
                throw new InvalidOperationException("Malformed expression.");
            }

            List<Instruction> program = new List<Instruction>();
            Emit(nodes.Pop(), program);
            return program.ToArray();
        }

        /// <summary>
        /// Recursively walks the transient AST, appending short-circuiting bytecode to
        /// <paramref name="program"/>. Jump targets for AND/OR are backpatched once the right
        /// operand has been emitted.
        /// </summary>
        private static void Emit(INode node, List<Instruction> program)
        {
            switch (node)
            {
                case OperandNode operand:
                    program.Add(Instruction.PushOperand(operand.ActiveState));
                    break;

                case NotNode not:
                    Emit(not.Child, program);
                    program.Add(Instruction.Not());
                    break;

                case AndNode and:
                    Emit(and.Left, program);
                    int andJump = program.Count;
                    program.Add(Instruction.Jump(OpCode.JumpIfFalse, 0));
                    Emit(and.Right, program);
                    program[andJump] = Instruction.Jump(OpCode.JumpIfFalse, program.Count);
                    break;

                case OrNode or:
                    Emit(or.Left, program);
                    int orJump = program.Count;
                    program.Add(Instruction.Jump(OpCode.JumpIfTrue, 0));
                    Emit(or.Right, program);
                    program[orJump] = Instruction.Jump(OpCode.JumpIfTrue, program.Count);
                    break;

                case XorNode xor:
                    // XOR cannot short-circuit: evaluate the left operand, save it on the stack,
                    // evaluate the right operand, then combine.
                    Emit(xor.Left, program);
                    program.Add(Instruction.Push());
                    Emit(xor.Right, program);
                    program.Add(Instruction.Xor());
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Cannot emit unknown node type {node?.GetType().Name ?? "null"}.");
            }
        }

        /// <summary>
        /// Computes the maximum operand-stack depth required to evaluate <paramref name="program"/>,
        /// i.e. the deepest nesting of XOR left operands held simultaneously.
        /// </summary>
        private static int ComputeStackSize(Instruction[] program)
        {
            int max = 0;
            int depth = 0;
            for (int i = 0; i < program.Length; i++)
            {
                switch (program[i].Op)
                {
                    case OpCode.Push:
                        depth++;
                        if (depth > max)
                        {
                            max = depth;
                        }
                        break;
                    case OpCode.Xor:
                        depth--;
                        break;
                }
            }
            return max;
        }

        private static int Precedence(TokenType op)
        {
            switch (op)
            {
                case TokenType.Not:
                    return 4;
                case TokenType.And:
                    return 3;
                case TokenType.Xor:
                    return 2;
                case TokenType.Or:
                    return 1;
                default:
                    return 0;
            }
        }

        private static void ApplyOperator(TokenType op, Stack<INode> operands)
        {
            switch (op)
            {
                case TokenType.Not:
                    if (operands.Count < 1)
                    {
                        throw new InvalidOperationException("NOT is missing an operand.");
                    }
                    operands.Push(new NotNode(operands.Pop()));
                    break;

                case TokenType.And:
                case TokenType.Or:
                case TokenType.Xor:
                    if (operands.Count < 2)
                    {
                        throw new InvalidOperationException(
                            $"Binary operator {op} is missing an operand.");
                    }
                    INode right = operands.Pop();
                    INode left = operands.Pop();
                    INode node;
                    switch (op)
                    {
                        case TokenType.And:
                            node = new AndNode(left, right);
                            break;
                        case TokenType.Or:
                            node = new OrNode(left, right);
                            break;
                        default:
                            node = new XorNode(left, right);
                            break;
                    }
                    operands.Push(node);
                    break;

                default:
                    throw new InvalidOperationException($"Cannot apply operator {op}.");
            }
        }

        /// <summary>
        /// Attempts to compile the current token list without mutating runtime state. Useful for
        /// editor-time validation of the authored expression.
        /// </summary>
        /// <param name="error">The compilation error message, or <c>null</c> on success.</param>
        /// <returns><c>true</c> if the token sequence forms a valid expression.</returns>
        public bool TryValidate(out string error)
        {
            try
            {
                Compile(out _);
                error = null;
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        static ActiveStateExpression()
        {
            ActiveStateDebugTree.RegisterModel<ActiveStateExpression>(new DebugModel());
        }

        private class DebugModel : ActiveStateModel<ActiveStateExpression>
        {
            protected override Task<IEnumerable<IActiveState>> GetChildrenAsync(ActiveStateExpression instance)
            {
                return Task.FromResult<IEnumerable<IActiveState>>(instance._operands);
            }
        }

        #region Inject
        /// <summary>
        /// Injects all required dependencies for a dynamically instantiated
        /// <see cref="ActiveStateExpression"/>. This method is used for dependency injection and testing.
        /// </summary>
        /// <param name="tokens">The ordered infix token list describing the expression.</param>
        public void InjectAllActiveStateExpression(List<ExpressionToken> tokens)
        {
            InjectTokens(tokens);
        }

        /// <summary>
        /// Injects the token list describing the expression. This method is designed to support
        /// dependency injection for unit testing.
        /// </summary>
        /// <param name="tokens">The ordered infix token list describing the expression.</param>
        public void InjectTokens(List<ExpressionToken> tokens)
        {
            _tokens = tokens;
            Recompile();
        }
        #endregion
    }
}
