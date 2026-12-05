# Builds two tiny ONNX models for tests: a segmentation model (picture -> 1-channel map: "redness")
# and an inpainting model LaMa-style (image 0..1, mask 1=hole -> image 0..255; fills holes with the mean colour of the known pixels).
import onnx, numpy as np, sys
from onnx import helper, TensorProto, numpy_helper
out=sys.argv[1]
# segmentation: y = sigmoid(10*(R - (G+B)/2)) with ImageNet-normalised input → undo normalisation first
X=helper.make_tensor_value_info('input',TensorProto.FLOAT,[1,3,320,320])
Y=helper.make_tensor_value_info('mask',TensorProto.FLOAT,[1,1,320,320])
std=numpy_helper.from_array(np.array([0.229,0.224,0.225],np.float32).reshape(1,3,1,1),'std')
mean=numpy_helper.from_array(np.array([0.485,0.456,0.406],np.float32).reshape(1,3,1,1),'mean')
w=numpy_helper.from_array(np.array([40,-20,-20],np.float32).reshape(1,3,1,1),'w')
nodes=[helper.make_node('Mul',['input','std'],['a']),helper.make_node('Add',['a','mean'],['rgb']),
 helper.make_node('Mul',['rgb','w'],['b']),helper.make_node('ReduceSum',['b','axes'],['c'],keepdims=1),helper.make_node('Sigmoid',['c'],['mask'])]
axes=numpy_helper.from_array(np.array([1],np.int64),'axes')
g=helper.make_graph(nodes,'redness',[X],[Y],[std,mean,w,axes])
m=helper.make_model(g,producer_name='ledge-tests',opset_imports=[helper.make_opsetid('',13)]); m.ir_version=8
onnx.checker.check_model(m); onnx.save(m,out+'/test_u2net_redness.onnx')
# inpainting: out = 255*(img*(1-mask) + mask*meanColour), meanColour = sum(img*(1-mask))/sum(1-mask) per channel
I=helper.make_tensor_value_info('image',TensorProto.FLOAT,[1,3,256,256])
M=helper.make_tensor_value_info('mask',TensorProto.FLOAT,[1,1,256,256])
O=helper.make_tensor_value_info('output',TensorProto.FLOAT,[1,3,256,256])
one=numpy_helper.from_array(np.array(1,np.float32),'one'); k=numpy_helper.from_array(np.array(255,np.float32),'k')
ax=numpy_helper.from_array(np.array([2,3],np.int64),'ax')
nodes=[helper.make_node('Sub',['one','mask'],['keep']),helper.make_node('Mul',['image','keep'],['known']),
 helper.make_node('ReduceSum',['known','ax'],['s'],keepdims=1),helper.make_node('ReduceSum',['keep','ax'],['n'],keepdims=1),
 helper.make_node('Div',['s','n'],['meanc']),helper.make_node('Mul',['mask','meanc'],['fill']),helper.make_node('Add',['known','fill'],['res']),
 helper.make_node('Mul',['res','k'],['output'])]
g=helper.make_graph(nodes,'meanfill',[I,M],[O],[one,k,ax])
m=helper.make_model(g,producer_name='ledge-tests',opset_imports=[helper.make_opsetid('',13)]); m.ir_version=8
onnx.checker.check_model(m); onnx.save(m,out+'/test_lama_meanfill.onnx')
