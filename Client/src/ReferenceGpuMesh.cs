using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal static class ReferenceGpuMesh
    {
        const int MaximumBuffer = 2 * 1024 * 1024;

        internal static Mesh CopyPositions(Mesh source)
        {
            if (!SystemInfo.supportsAsyncGPUReadback || !BitConverter.IsLittleEndian ||
                source.vertexCount < 3 || source.vertexCount > 32768 || source.subMeshCount < 1 || source.subMeshCount > 8 ||
                !source.HasVertexAttribute(VertexAttribute.Position) ||
                source.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32 ||
                source.GetVertexAttributeDimension(VertexAttribute.Position) != 3) return null;

            Mesh copy = null;
            try
            {
                int stream = source.GetVertexAttributeStream(VertexAttribute.Position);
                int stride = source.GetVertexBufferStride(stream);
                int offset = source.GetVertexAttributeOffset(VertexAttribute.Position);
                if (offset < 0 || offset > stride - 12) return null;
                var positionData = Read(source.GetVertexBuffer(stream));
                var indexData = Read(source.GetIndexBuffer());
                if (positionData == null || indexData == null || (long)source.vertexCount * stride > positionData.Length) return null;
                var vertices = new Vector3[source.vertexCount];
                for (int i = 0; i < vertices.Length; i++)
                {
                    int start = i * stride + offset;
                    var position = new Vector3(BitConverter.ToSingle(positionData, start), BitConverter.ToSingle(positionData, start + 4),
                        BitConverter.ToSingle(positionData, start + 8));
                    if (!Finite(position.x) || !Finite(position.y) || !Finite(position.z)) return null;
                    vertices[i] = position;
                }

                int indexBytes = source.indexFormat == IndexFormat.UInt16 ? 2 : 4;
                var submeshes = new int[source.subMeshCount][];
                for (int i = 0; i < source.subMeshCount; i++)
                {
                    var submesh = source.GetSubMesh(i);
                    if (submesh.topology != MeshTopology.Triangles || submesh.indexCount < 3 || submesh.indexCount % 3 != 0 ||
                        submesh.indexStart < 0 || (submesh.indexStart + (long)submesh.indexCount) * indexBytes > indexData.Length)
                        return null;
                    var indices = new int[submesh.indexCount];
                    for (int j = 0; j < indices.Length; j++)
                    {
                        int start = (submesh.indexStart + j) * indexBytes;
                        long index = (indexBytes == 2 ? BitConverter.ToUInt16(indexData, start) :
                            BitConverter.ToUInt32(indexData, start)) + (long)submesh.baseVertex;
                        if (index < 0 || index >= vertices.Length) return null;
                        indices[j] = (int)index;
                    }
                    submeshes[i] = indices;
                }

                copy = new Mesh { name = source.name + " (AmmoGraph query)", vertices = vertices, subMeshCount = submeshes.Length };
                for (int i = 0; i < submeshes.Length; i++)
                    copy.SetIndices(submeshes[i], MeshTopology.Triangles, i, false);
                copy.bounds = source.bounds;
                return copy;
            }
            catch (Exception error) when (error is InvalidOperationException || error is ArgumentException ||
                error is NotSupportedException || error is UnityException)
            {
                if (copy != null) Object.Destroy(copy);
                return null;
            }
        }

        static byte[] Read(GraphicsBuffer buffer)
        {
            using (buffer)
            {
                if (buffer == null || buffer.count < 1 || (long)buffer.count * buffer.stride > MaximumBuffer) return null;
                var request = AsyncGPUReadback.Request(buffer);
                request.WaitForCompletion();
                return request.hasError ? null : request.GetData<byte>().ToArray();
            }
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
