"""Makes the two model files that can't be downloaded as they are.

  models.py half sface.onnx out.onnx          stores the weights in half the space. Every calculation stays the same size.
  models.py se 4_0_0_80x80_MiniFASNetV1SE.pth folder out.onnx
      turns Minivision's second model into ONNX. The folder is src/model_lib of minivision-ai/Silent-Face-Anti-Spoofing.
Made with onnx 1.24.0 and torch 2.16.0. Other versions can give a file that works but has another checksum.
"""
import pickle, sys, types


def half(source, out):
    import numpy, onnx
    from onnx import helper, numpy_helper
    model = onnx.load(source)
    graph, casts, kept = model.graph, [], []
    for t in graph.initializer:
        if t.data_type == onnx.TensorProto.FLOAT and numpy.prod(t.dims) > 256:
            kept.append(numpy_helper.from_array(numpy_helper.to_array(t).astype(numpy.float16), t.name + "_16"))
            casts.append(helper.make_node("Cast", [t.name + "_16"], [t.name], to=onnx.TensorProto.FLOAT, name=t.name + "_c"))
        else:
            kept.append(t)
    changed = {c.output[0] for c in casts}
    nodes, inputs = list(graph.node), [i for i in graph.input if i.name not in changed]
    for field, new in (graph.initializer, kept), (graph.node, casts + nodes), (graph.input, inputs):
        del field[:]
        field.extend(new)
    onnx.save(model, out)


def se(source, folder, out):
    import torch
    sys.path.insert(0, folder)
    import MiniFASNet

    class Weights(pickle.Unpickler):
        """The old file format could run anything while it's read, so only numbers are let through."""
        def find_class(self, module, name):
            if (module, name) not in {("collections", "OrderedDict"), ("torch._utils", "_rebuild_tensor_v2"), ("torch", "FloatStorage"), ("torch", "LongStorage")}:
                raise ValueError(f"unexpected {module}.{name}")
            return super().find_class(module, name)

    reader = types.ModuleType("reader")
    reader.Unpickler, reader.load = Weights, lambda f, **k: Weights(f, **k).load()
    saved = torch.load(source, map_location="cpu", weights_only=False, pickle_module=reader)
    net = MiniFASNet.MiniFASNetV1SE(embedding_size=128, conv6_kernel=(5, 5), num_classes=3, img_channel=3)
    net.load_state_dict({k.replace("module.", "", 1): v for k, v in saved.items()})
    net.eval()
    torch.onnx.export(net, torch.zeros(1, 3, 80, 80), out, opset_version=13, input_names=["input"], output_names=["output"], dynamo=False)


{"half": half, "se": se}[sys.argv[1]](*sys.argv[2:])
