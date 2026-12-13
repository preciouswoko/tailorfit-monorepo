import 'dart:typed_data';

import '../entities/custom_request_entities.dart';

abstract interface class CustomRequestRepository {
  Future<CustomRequestDetail> createDraft(CreateCustomRequestInput input);

  Future<CustomRequestPhotoUploadSlot> requestPhotoUpload({
    required String requestId,
    required String contentType,
  });

  Future<void> uploadPhotoBytes({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  });

  Future<void> deletePhoto({
    required String requestId,
    required String photoId,
  });

  Future<PublishCustomRequestResult> publishRequest(String requestId);

  Future<CustomRequestDetail> closeRequest(String requestId);

  Future<CustomRequestPage> listMyRequests({
    String? status,
    int page = 1,
    int pageSize = 20,
  });

  Future<CustomRequestDetail> getRequestDetail(String requestId);

  Future<TailorCustomRequestBoardPage> listTailorBoard({
    bool? hasMaterial,
    String? category,
    bool quotedOnly = false,
    int page = 1,
    int pageSize = 20,
  });

  Future<CustomRequestQuote> submitQuote({
    required String requestId,
    required SubmitCustomQuoteInput input,
  });

  Future<void> withdrawQuote(String requestId);
}
