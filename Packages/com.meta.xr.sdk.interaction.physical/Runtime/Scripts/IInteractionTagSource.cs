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
    /// Something that carries <see cref="InteractionTag"/>s and can be found by its
    /// <see cref="UniqueId"/>, such as an <see cref="Interactor"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="InteractionTagFilter"/> is given only an interactor id. It finds the tags by looking
    /// the id up with <c>UniqueId.TryGetInstance&lt;IInteractionTagSource&gt;(id, out source)</c> and
    /// reading <see cref="Tags"/>. For that lookup to succeed, the object must get its id from
    /// <see cref="UniqueId.Next(object)"/>, passing itself, so the id resolves back to it.
    /// <see cref="Interactor"/> does this. To make another kind of source filterable by tags, implement
    /// this interface and obtain its id the same way. A source that cannot be found this way has no
    /// tags as far as tag filters are concerned, so they do not accept it.
    /// </remarks>
    public interface IInteractionTagSource
    {
        /// <summary>
        /// This source's tags. Read each time a tag filter is asked about this source, so changes are
        /// seen the next time filters are asked (see <see cref="IInteractionFilter"/>). May be null,
        /// which is treated as no tags.
        /// </summary>
        InteractionTagList Tags { get; }
    }
}
