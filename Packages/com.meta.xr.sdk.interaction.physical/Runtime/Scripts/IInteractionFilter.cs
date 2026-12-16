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

namespace Meta.XR.Interaction
{
    /// <summary>
    /// Decides whether an event listener on an <see cref="Interactable"/> wants events from a given
    /// interactor. The interactor is identified only by its id.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The id.</b> The id passed to <see cref="Accepts"/> is the interactor's
    /// <see cref="Interactor.Id"/>, which is also the source id of the connector it connects with. It
    /// is a <see cref="UniqueId"/>. A filter that needs to know more about the interactor looks it up
    /// with <see cref="UniqueId.TryGetInstance{TInstance}"/>: for example as an
    /// <see cref="IInteractionTagSource"/> to read its tags, as <see cref="InteractionTagFilter"/>
    /// does, or as an <see cref="Interactor"/>. The lookup can fail, for example for a source that is
    /// not an Interactor or is not registered with <see cref="UniqueId"/>; the filter then decides for
    /// itself, usually by returning false. The <see cref="Interactable"/> itself knows nothing about
    /// tags or any other interactor property; it only passes ids to filters.
    /// </para>
    /// <para>
    /// <b>When filters are asked.</b> An <see cref="Interactable"/> calls <see cref="Accepts"/> in
    /// exactly three situations, and never once per event:
    /// <list type="number">
    /// <item><description>When an interactor chooses its candidates, through
    /// <see cref="Interactable.AcceptsInteractor"/>. The interactable is a candidate for the
    /// interactor if any listener's filter accepts it. This typically happens every frame for each
    /// nearby interactable, so <see cref="Accepts"/> should be cheap.</description></item>
    /// <item><description>When an interactor connects, which happens when it starts hovering, through
    /// <see cref="Interactable.ConnectTo"/>. Each listener whose filter accepts the interactor is
    /// subscribed to that interactor's connection.</description></item>
    /// <item><description>When a listener is added while interactors are already connected. The new
    /// listener is subscribed to each existing connection its filter accepts.</description></item>
    /// </list>
    /// Once a listener is subscribed to a connection, it receives every event on that connection until
    /// the interactor disconnects or the listener is removed. Filters are not asked again for those
    /// events.
    /// </para>
    /// <para>
    /// <b>When an answer changes.</b> A filter's answer may change over time, for example because it
    /// depends on game state. Candidacy follows the change straight away, because filters are asked
    /// each time candidates are chosen; if no listener accepts an interactor any more, the interactor
    /// stops treating the interactable as a candidate, which ends its hover and closes its connection.
    /// Which listeners receive an already-open connection's events is not re-evaluated: a change
    /// applies to connections opened afterwards. To apply a change to open connections, re-register
    /// the listener, for example with <see cref="InteractableElementConnection.SetFilter"/>.
    /// </para>
    /// <para>
    /// <b>Rules for implementations.</b> <see cref="Accepts"/> must not have side effects, and must give
    /// the same answer for the same id until something the filter depends on changes. Returning true
    /// for every id is valid; see <see cref="UnfilteredInteractionFilter"/>.
    /// </para>
    /// </remarks>
    public interface IInteractionFilter
    {
        /// <summary>
        /// Returns whether events from the interactor with id <paramref name="interactorId"/> are
        /// wanted.
        /// </summary>
        /// <param name="interactorId">
        /// The interactor's <see cref="UniqueId"/>, as described in the remarks on
        /// <see cref="IInteractionFilter"/>.
        /// </param>
        /// <returns>True to receive that interactor's events; false to ignore them.</returns>
        bool Accepts(ulong interactorId);
    }

    /// <summary>
    /// A filter that accepts every interactor, without looking anything up.
    /// </summary>
    /// <remarks>
    /// A listener using this filter receives events from every interactor, and makes its interactable
    /// a candidate for every interactor, including ones that cannot otherwise use it.
    /// </remarks>
    public sealed class UnfilteredInteractionFilter : IInteractionFilter
    {
        public static UnfilteredInteractionFilter Instance { get; } = new UnfilteredInteractionFilter();

        private UnfilteredInteractionFilter() { }

        /// <inheritdoc />
        public bool Accepts(ulong interactorId) => true;
    }
}
