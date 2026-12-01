using StealDeal.Services.Store.Application.Common;
using StealDeal.Services.Store.Application.DTOs.Events;
using StealDeal.Services.Store.Application.DTOs.Requests;
using StealDeal.Services.Store.Application.DTOs.Responses;
using StealDeal.Services.Store.Application.Exceptions;
using StealDeal.Services.Store.Application.Mappings;
using StealDeal.Services.Store.Application.Services.Interfaces;
using StealDeal.Services.Store.Domain.Interfaces;
using StealDeal.Services.Store.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace StealDeal.Services.Store.Application.Services
{
    public class StoreProfileService : IStoreProfileService
    {
        private readonly IStoreProfileRepository _storeRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IOutboxMessageRepository _outboxMessageRepository;
        private readonly IS3StorageService _s3StorageService;

        public StoreProfileService(
            IStoreProfileRepository storeRepository,
            IUnitOfWork unitOfWork,
            IOutboxMessageRepository outboxMessageRepository,
            IS3StorageService s3StorageService)
        {
            _storeRepository = storeRepository;
            _unitOfWork = unitOfWork;
            _outboxMessageRepository = outboxMessageRepository;
            _s3StorageService = s3StorageService;
        }

        public async Task<StoreProfileResponse> CreateAsync(Guid ownerId, CreateStoreRequest request)
        {
            var alreadyExists = await _storeRepository.ExistsByOwnerIdAsync(ownerId);
            if (alreadyExists)
                throw new ConflictException("You already have a store.");

            var store = request.ToEntity(ownerId);

            await _storeRepository.AddAsync(store);
            await _unitOfWork.SaveChangesAsync();

            return store.ToResponse();
        }

        public async Task<StoreProfileResponse> UpdateAsync(Guid storeId, Guid ownerId, UpdateStoreRequest request)
        {
            var store = await _storeRepository.GetByIdAsync(storeId);
            if (store is null)
                throw new NotFoundException("Store not found.");

            if (store.OwnerId != ownerId)
                throw new ForbiddenException("You do not own this store.");

            request.UpdateEntity(store);

            _storeRepository.Update(store);
            await _unitOfWork.SaveChangesAsync();

            return store.ToResponse();
        }

        public async Task<StoreProfileResponse> GetByIdAsync(Guid id)
        {
            var store = await _storeRepository.GetByIdAsync(id);
            if (store is null)
                throw new NotFoundException("Store not found.");

            return store.ToResponse();
        }

        public async Task<StoreProfileResponse> GetMyStoreAsync(Guid ownerId)
        {
            var store = await _storeRepository.GetByOwnerIdAsync(ownerId);
            if (store is null)
                throw new NotFoundException("You do not have a store yet.");

            return store.ToResponse();
        }

        public async Task<List<StoreProfileResponse>> GetAllAsync()
        {
            var stores = await _storeRepository.GetAllAsync();
            return stores.Select(s => s.ToResponse()).ToList();
        }

        public async Task<List<StoreProfileResponse>> GetNearbyAsync(NearbyQueryRequest request)
        {
            var (lat, lng) = request.ResolveCoordinates();
            var radiusKm = request.GetClampedRadius();
            var limit = request.GetClampedLimit();

            var (minLat, maxLat, minLng, maxLng) = GeoCalculator.CalculateBoundingBox(lat, lng, radiusKm);

            var candidates = await _storeRepository.GetNearbyCandidatesAsync(
                minLat,
                maxLat,
                minLng,
                maxLng,
                request.GetSearchQuery(),
                request.Category);

            var items = candidates
                .Select(s => new
                {
                    Store = s,
                    Distance = GeoCalculator.CalculateDistanceKm(lat, lng, s.Latitude!.Value, s.Longitude!.Value)
                })
                .Where(x => x.Distance <= radiusKm);

            var sortBy = request.GetNormalizedSortBy();
            var desc = request.IsDescending();

            var sorted = (sortBy, desc) switch
            {
                ("rating", false) => items.OrderBy(x => x.Store.RatingScore).ThenBy(x => x.Distance),
                ("rating", true)  => items.OrderByDescending(x => x.Store.RatingScore).ThenBy(x => x.Distance),
                ("name", false)   => items.OrderBy(x => x.Store.Name).ThenBy(x => x.Distance),
                ("name", true)    => items.OrderByDescending(x => x.Store.Name).ThenBy(x => x.Distance),
                (_, true)         => items.OrderByDescending(x => x.Distance),
                _                 => items.OrderBy(x => x.Distance)
            };

            return sorted
                .Take(limit)
                .Select(x => x.Store.ToResponse(x.Distance))
                .ToList();
        }

        public async Task VerifyStoreAsync(Guid storeId)
        {
            var store = await _storeRepository.GetByIdAsync(storeId);
            if (store is null)
                throw new NotFoundException("Store not found.");
            if (store.IsVerify)
            {
                return;
            }

            store.IsVerify = true;
            store.UpdatedAt = DateTime.UtcNow;

            var payload = JsonSerializer.Serialize(new StoreVerifiedEvent
            {
                StoreId = storeId,
                OwnerId = store.OwnerId,
            });

            await _outboxMessageRepository.AddAsync(new OutboxMessage
            {
                ExchangeName = "stealdeal.events",
                ExchangeType = "topic",
                RoutingKey = "store.verified",
                EventType = "StoreVerifiedEvent",
                Payload = payload,
                Status = "Pending"
            });

            _storeRepository.Update(store);
            //saves StoreProfile and OutboxMessage together
            await _unitOfWork.SaveChangesAsync();
        }

        public async Task RejectPendingStoreAsync(Guid storeId)
        {
            var store = await _storeRepository.GetByIdAsync(storeId);
            if (store is null)
                throw new NotFoundException("Store not found.");

            if (store.IsVerify)
                throw new BadRequestException("Cannot reject a store that has already been verified.");

            _storeRepository.Delete(store);
            await _unitOfWork.SaveChangesAsync();
        }

        public async Task ToggleActiveAsync(Guid storeId)
        {
            var store = await _storeRepository.GetByIdAsync(storeId);
            if (store is null)
                throw new NotFoundException("Store not found.");

            store.IsActive = !store.IsActive;
            store.UpdatedAt = DateTime.UtcNow;

            _storeRepository.Update(store);
            await _unitOfWork.SaveChangesAsync();
        }

        public async Task<List<PendingStoreResponse>> GetPendingVerificationAsync()
        {
            var pendingStores = await _storeRepository.GetPendingVerificationAsync();
            return pendingStores.Select(s => s.ToPendingResponse()).ToList();
        }

        public async Task<StoreProfileResponse> UploadAvatarAsync(
            Guid ownerId,
            FileUploadRequest image,
            CancellationToken cancellationToken = default)
        {
            var store = await _storeRepository.GetByOwnerIdAsync(ownerId);
            if (store is null)
                throw new NotFoundException("You do not have a store yet.");

            using (image.Stream)
            {
                var avatarUrl = await _s3StorageService.UploadImageAsync(
                    image.Stream,
                    image.FileName,
                    image.ContentType,
                    image.Length,
                    $"stores/{store.Id}/avatar",
                    cancellationToken);
                store.AvatarUrl = avatarUrl;
            }

            store.UpdatedAt = DateTime.UtcNow;
            _storeRepository.Update(store);
            await _unitOfWork.SaveChangesAsync();

            return store.ToResponse();
        }
    }
}
