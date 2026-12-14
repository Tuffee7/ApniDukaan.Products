using AutoMapper;
using FluentValidation;
using FluentValidation.Results;
using Products.Business.RabbitMQ;
using Products.Business.RequestDto;
using Products.Business.ResponseDto;
using Products.Business.ServiceContracts;
using Products.Data.RepositoryContracts;
using Products.DataLayer.Entities;
using System.Linq.Expressions;

namespace Products.Business.Services
{
    public class ProductService : IProductService
    {
        private readonly IValidator<ProductAddRequest> _productAddValidator;
        private readonly IValidator<ProductUpdateRequest> _productUpdateValidator;
        private readonly IMapper _mapper;
        private readonly IProductRepository _productRepository;
        private readonly IRabbitMQPublisher _rabbitMQPublisher;

        public ProductService(IValidator<ProductAddRequest> productAddValidator, 
                              IValidator<ProductUpdateRequest> productUpdateValidator, 
                              IMapper mapper, 
                              IProductRepository productRepository,
                              IRabbitMQPublisher rabbitMQPublisher)
        {
            _productAddValidator = productAddValidator;
            _productUpdateValidator = productUpdateValidator;
            _mapper = mapper;
            _productRepository = productRepository;
            _rabbitMQPublisher = rabbitMQPublisher;
        }

        /// <summary>
        /// Adds a new product to the repository after validating the input request.
        /// </summary>
        /// <param name="productAddRequest"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"></exception>
        /// <exception cref="ArgumentException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<ProductResponse?> AddProduct(ProductAddRequest productAddRequest)
        {
            if (productAddRequest == null)
            {
                throw new ArgumentNullException(nameof(productAddRequest), "Product add request cannot be null");
            }

            // Validate the productAddRequest using FluentValidation
            ValidationResult validationResult = await _productAddValidator.ValidateAsync(productAddRequest);
            if (!validationResult.IsValid)
            {
                string errorMessage = string.Join(", ", validationResult.Errors.Select(error => error.ErrorMessage));
                throw new ArgumentException(errorMessage);
            }

            // Map the ProductAddRequest to Product entity
            var product = _mapper.Map<Product>(productAddRequest);
            if (product == null)
            {
                throw new InvalidOperationException("Mapping from ProductAddRequest to Product failed.");
            }

            // Add the product to the repository
            var addedProduct = await _productRepository.AddProductAsync(product);

            if (addedProduct == null)
            {
                throw new InvalidOperationException("Failed to add the product.");
            }

            // Map the added Product entity back to ProductResponse
            return _mapper.Map<ProductResponse>(addedProduct);
        }

        public async Task<bool> DeleteProduct(Guid id)
        {
            var existingProduct = await _productRepository.GetSingleProductByConditionAsync(p => p.ProductID == id);
            if (existingProduct == null)
            {
                throw new InvalidOperationException("Product not found.");
            }
            
            bool isDeleted = await _productRepository.DeleteProductAsync(id);

            if (isDeleted)
            {
                string routingKey = "product.delete";

                ProductDeletionMessage message = new ProductDeletionMessage(existingProduct.ProductID, existingProduct.ProductName);
                
                _rabbitMQPublisher.Publish(routingKey, message);
            }

            return isDeleted;
        }

        public async Task<List<ProductResponse?>> GetProducts()
        {
            IEnumerable<Product?> products = await _productRepository.GetProductsAsync();

            if (products == null)
                return null;

            IEnumerable<ProductResponse?> productResponse = _mapper.Map<IEnumerable<ProductResponse>>(products);

            return productResponse.ToList();
        }

        public async Task<List<ProductResponse?>> GetProductsByCondition(Expression<Func<Product, bool>> condition)
        {
            IEnumerable<Product?> products = await _productRepository.GetProductsByConditionAsync(condition);
            if (products == null)
                return null;

            IEnumerable<ProductResponse?> productResponse = _mapper.Map<IEnumerable<ProductResponse>>(products);

            return productResponse.ToList();
        }

        public async Task<ProductResponse?> GetSingleProductByCondition(Expression<Func<Product, bool>> condition)
        {
            Product? product = await _productRepository.GetSingleProductByConditionAsync(condition);

            if (product == null)
                return null;

            ProductResponse? productResponse = _mapper.Map<ProductResponse>(product);

            return productResponse;
        }

        public async Task<ProductResponse?> UpdateProduct(ProductUpdateRequest productUpdateRequest)
        {
            Product? existingProduct = await _productRepository.GetSingleProductByConditionAsync(p => p.ProductID == productUpdateRequest.ProductID);
            if (existingProduct == null)
            {
                throw new InvalidOperationException("Product not found.");
            }

            var validationResult = await _productUpdateValidator.ValidateAsync(productUpdateRequest);
            if (!validationResult.IsValid)
            {
                string errorMessage = string.Join(", ", validationResult.Errors.Select(error => error.ErrorMessage));
                throw new ArgumentException(errorMessage);
            }

            // Map the ProductUpdateRequest to the existing Product entity
            Product? product = _mapper.Map<Product>(productUpdateRequest);

            // Check if product name is changed and publish a message to RabbitMQ if it is.
            bool isProductNameChanged = !string.Equals(existingProduct.ProductName, productUpdateRequest.ProductName, StringComparison.OrdinalIgnoreCase);

            // Update the product in the repository
            var updatedProduct = await _productRepository.UpdateProductAsync(product);

            if (updatedProduct == null)
            {
                throw new InvalidOperationException("Failed to update the product.");
            }

            // Publish a message to RabbitMQ if the product name has changed
            if (isProductNameChanged)
            {
                string routingKey = "product.update.name";

                var message = new ProductNameUpdateMessage(updatedProduct.ProductID, updatedProduct.ProductName);

                _rabbitMQPublisher.Publish(routingKey, message);
            }

            // Map the updated Product entity back to ProductResponse
            ProductResponse? updatedProductResponse = _mapper.Map<ProductResponse?>(updatedProduct);

            return updatedProductResponse;
        }
    }
}
