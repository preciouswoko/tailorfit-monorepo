import 'dart:typed_data';

import '../../domain/entities/custom_request_entities.dart';
import '../../domain/repositories/custom_request_repository.dart';
import '../datasources/custom_request_remote_datasource.dart';

class CustomRequestRepositoryImpl implements CustomRequestRepository {
  final CustomRequestRemoteDatasource _datasource;

  const CustomRequestRepositoryImpl(this._datasource);

  @override
  Future<CustomRequestDetail> createDraft(CreateCustomRequestInput input) =>
      _datasource.createDraft(input);

  @override
  Future<CustomRequestPhotoUploadSlot> requestPhotoUpload({
    required String requestId,
    required String contentType,
  }) =>
      _datasource.requestPhotoUpload(
        requestId: requestId,
        contentType: contentType,
      );

  @override
  Future<void> uploadPhotoBytes({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) =>
      _datasource.uploadPhotoBytes(
        uploadUrl: uploadUrl,
        bytes: bytes,
        contentType: contentType,
      );

  @override
  Future<void> deletePhoto({
    required String requestId,
    required String photoId,
  }) =>
      _datasource.deletePhoto(requestId: requestId, photoId: photoId);

  @override
  Future<PublishCustomRequestResult> publishRequest(String requestId) =>
      _datasource.publishRequest(requestId);

  @override
  Future<CustomRequestDetail> closeRequest(String requestId) =>
      _datasource.closeRequest(requestId);

  @override
  Future<CustomRequestPage> listMyRequests({
    String? status,
    int page = 1,
    int pageSize = 20,
  }) =>
      _datasource.listMyRequests(
        status: status,
        page: page,
        pageSize: pageSize,
      );

  @override
  Future<CustomRequestDetail> getRequestDetail(String requestId) =>
      _datasource.getRequestDetail(requestId);

  @override
  Future<TailorCustomRequestBoardPage> listTailorBoard({
    bool? hasMaterial,
    String? category,
    bool quotedOnly = false,
    int page = 1,
    int pageSize = 20,
  }) =>
      _datasource.listTailorBoard(
        hasMaterial: hasMaterial,
        category: category,
        quotedOnly: quotedOnly,
        page: page,
        pageSize: pageSize,
      );

  @override
  Future<CustomRequestQuote> submitQuote({
    required String requestId,
    required SubmitCustomQuoteInput input,
  }) =>
      _datasource.submitQuote(requestId: requestId, input: input);

  @override
  Future<void> withdrawQuote(String requestId) =>
      _datasource.withdrawQuote(requestId);
}
