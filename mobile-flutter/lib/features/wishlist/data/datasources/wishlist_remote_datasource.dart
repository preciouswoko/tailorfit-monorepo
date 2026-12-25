import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/wishlist_entities.dart';

class WishlistRemoteDatasource {
  final Dio _dio;

  const WishlistRemoteDatasource(this._dio);

  Future<Wishlist> getMyWishlist() => _readList(
        () => _dio.get<Map<String, dynamic>>(ApiPaths.wishlist),
      );

  Future<Wishlist> addDesign(String designId) => _readList(
        () => _dio.post<Map<String, dynamic>>(
          ApiPaths.wishlistItems,
          data: {'designId': designId},
        ),
      );

  Future<void> removeDesign(String designId) async {
    try {
      await _dio.delete<void>(ApiPaths.wishlistItem(designId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> returnGift(String designId) async {
    try {
      await _dio.post<void>(ApiPaths.wishlistReturnGift(designId));
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<Wishlist> share() => _readList(
        () => _dio.post<Map<String, dynamic>>(ApiPaths.wishlistShare),
      );

  Future<void> stopSharing() async {
    try {
      await _dio.delete<void>(ApiPaths.wishlistShare);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<Wishlist> _readList(
    Future<Response<Map<String, dynamic>>> Function() request,
  ) async {
    try {
      final response = await request();
      return Wishlist.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
